using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Acoes_Fiis.DAOs.Interfaces;
using Acoes_Fiis.Data;
using Acoes_Fiis.DTOs.Pluggy;
using Acoes_Fiis.Models;

namespace Acoes_Fiis.Services
{
    /// <summary>
    /// Orquestra a leitura de contas bancárias, cartões de crédito e transações do Meu Pluggy
    /// (GET /accounts e GET /v2/transactions), categorização automática, detecção de duplicatas
    /// e importação para o Controle de Gastos (Financeiro).
    /// </summary>
    public class PluggyFinanceiroService
    {
        private static readonly string[] DonosValidos = { "Gabriel", "Ela", "Casal" };

        private readonly IFinanceiroDao _financeiroDao;
        private readonly PluggyService _pluggy;
        private readonly ConfiguracaoPluggy _config;

        public PluggyFinanceiroService(
            IFinanceiroDao financeiroDao,
            PluggyService pluggy,
            ConfiguracaoPluggy config)
        {
            _financeiroDao = financeiroDao;
            _pluggy = pluggy;
            _config = config;
        }

        public bool EstaProntoParaVisao(string visao) => _config.EstaProntoParaVisao(visao);
        public bool AutoCartaoAtivo => _config.SincronizacaoAutomaticaCartaoAtiva;
        public int IntervaloHorasCartao => _config.IntervaloHorasCartao;
        public DateTime? UltimaSincronizacaoCartao => _config.UltimaSincronizacaoCartao;
        public string? UltimoResumoCartao => _config.UltimoResumoCartao;

        public async Task<PluggyPreviaTransacoesResultadoDto> GerarPreviaTransacoesAsync(
            PluggyPreviaTransacoesRequestDto request,
            CancellationToken ct = default)
        {
            var resultado = new PluggyPreviaTransacoesResultadoDto();
            string visao = NormalizarVisao(request.Visao);

            if (!_config.TemCredenciais)
            {
                resultado.Sucesso = false;
                resultado.Mensagem = "Configure o Client ID e Client Secret do Meu Pluggy na tela da Carteira (botão Meu Pluggy → Configurar API).";
                return resultado;
            }

            var conexoes = _config.ObterConexoesParaVisao(visao);
            if (conexoes.Count == 0)
            {
                resultado.Sucesso = false;
                resultado.Mensagem = $"Nenhum Item ID do Meu Pluggy está cadastrado para a visão {visao}. Cadastre na tela da Carteira → Meu Pluggy.";
                return resultado;
            }

            DateTime hoje = DateTime.Today;
            DateTime dataInicio = (request.DataInicio ?? new DateTime(hoje.Year, hoje.Month, 1)).Date;
            DateTime dataFim = (request.DataFim ?? hoje).Date;
            if (dataFim < dataInicio) (dataInicio, dataFim) = (dataFim, dataInicio);

            // Carrega lançamentos já existentes no período (±2 dias de folga para fuso horário)
            var existentes = await _financeiroDao.ListarPorPeriodoEVisaoAsync(
                visao,
                dataInicio.AddDays(-2),
                dataFim.AddDays(2),
                somenteLeitura: true,
                ct);

            var assinaturasExistentes = existentes
                .Select(e => GerarAssinatura(e.Data, e.Valor, e.Descricao, e.Tipo, e.Dono))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var conexao in conexoes)
            {
                var status = await ConsultarStatusConexaoAsync(conexao, resultado.AvisosConsentimento, ct);
                resultado.Conexoes.Add(status);

                if (!status.Sucesso || status.AutorizacaoExpirada) continue;

                try
                {
                    var contas = await _pluggy.ListarContasAsync(conexao.ItemId, ct);

                    foreach (var conta in contas)
                    {
                        bool ehCartao = string.Equals(conta.Type, "CREDIT", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(conta.Subtype, "CREDIT_CARD", StringComparison.OrdinalIgnoreCase);

                        if (ehCartao && !request.IncluirCartao) continue;
                        if (!ehCartao && !request.IncluirContaBancaria) continue;

                        string nomeConta = !string.IsNullOrWhiteSpace(conta.MarketingName)
                            ? conta.MarketingName.Trim()
                            : !string.IsNullOrWhiteSpace(conta.Name)
                                ? conta.Name.Trim()
                                : (ehCartao ? "Cartão de Crédito" : "Conta Bancária");

                        resultado.Contas.Add(new PluggyContaResumoDto
                        {
                            AccountId = conta.Id,
                            Instituicao = status.Instituicao,
                            NomeConta = nomeConta,
                            Tipo = conta.Type ?? (ehCartao ? "CREDIT" : "BANK"),
                            Subtipo = conta.Subtype ?? string.Empty,
                            Saldo = conta.Balance ?? 0m,
                            Dono = conexao.Dono
                        });

                        var transacoes = await _pluggy.ListarTransacoesAsync(conta.Id, dataInicio, dataFim, ct);

                        foreach (var tx in transacoes)
                        {
                            if (request.IgnorarPendentes
                                && string.Equals(tx.Status, "PENDING", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            decimal valorBruto = tx.AmountInAccountCurrency ?? tx.Amount;
                            decimal valorAbs = Math.Round(Math.Abs(valorBruto), 2);
                            if (valorAbs <= 0m) continue;

                            // Na Pluggy: em contas BANK, CREDIT = entrada e DEBIT = saída (ou sinal de amount).
                            // Em cartões CREDIT, gastos normalmente vêm como DEBIT ou valor positivo.
                            string tipoFinanceiro = DeterminarTipoFinanceiro(tx, ehCartao, valorBruto);
                            if (tipoFinanceiro == "Entrada" && !request.IncluirEntradas) continue;
                            if (tipoFinanceiro == "Despesa" && !request.IncluirDespesas) continue;

                            string descricao = LimparDescricao(tx.Description ?? tx.DescriptionRaw);
                            if (ehCartao && EhPagamentoFatura(descricao)) continue;
                            string pagamento = DeterminarPagamento(tx, ehCartao, descricao);
                            string categoria = ClassificarCategoria(tx.Category, descricao, tipoFinanceiro);
                            DateTime dataLocal = tx.Date.Kind == DateTimeKind.Utc ? tx.Date.ToLocalTime().Date : tx.Date.Date;

                            string assinatura = GerarAssinatura(dataLocal, valorAbs, descricao, tipoFinanceiro, conexao.Dono);
                            bool jaExiste = assinaturasExistentes.Contains(assinatura);

                            resultado.Transacoes.Add(new PluggyTransacaoPreviaDto
                            {
                                PluggyId = tx.Id,
                                Data = dataLocal,
                                Descricao = descricao,
                                Valor = valorAbs,
                                Tipo = tipoFinanceiro,
                                Categoria = categoria,
                                Pagamento = pagamento,
                                Dono = conexao.Dono,
                                ContaOrigem = $"{status.Instituicao} · {nomeConta}",
                                CategoriaPluggy = tx.Category,
                                JaExiste = jaExiste,
                                Selecionado = !jaExiste
                            });
                        }
                    }
                }
                catch (Exception ex)
                {
                    status.Sucesso = false;
                    status.Mensagem = ex.Message;
                }
            }

            resultado.Transacoes = resultado.Transacoes
                .OrderByDescending(t => t.Data)
                .ThenBy(t => t.JaExiste)
                .ThenBy(t => t.Descricao, StringComparer.OrdinalIgnoreCase)
                .ToList();

            bool algumaOk = resultado.Conexoes.Any(c => c.Sucesso && !c.AutorizacaoExpirada);
            resultado.Sucesso = algumaOk;

            if (!algumaOk)
            {
                var erro = resultado.Conexoes.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c.Mensagem))?.Mensagem;
                resultado.Mensagem = erro ?? "Não foi possível consultar as contas no Meu Pluggy.";
            }
            else if (resultado.Transacoes.Count == 0)
            {
                resultado.Mensagem = $"Nenhuma transação encontrada entre {dataInicio:dd/MM/yyyy} e {dataFim:dd/MM/yyyy}.";
            }
            else
            {
                resultado.Mensagem = $"{resultado.Transacoes.Count} transações encontradas ({resultado.Novas} novas, {resultado.Duplicadas} já lançadas no controle).";
            }

            return resultado;
        }

        public async Task<PluggyImportarTransacoesResultadoDto> ImportarTransacoesAsync(
            PluggyImportarTransacoesRequestDto request,
            CancellationToken ct = default)
        {
            string visao = NormalizarVisao(request.Visao);
            var selecionadas = (request.TransacoesSelecionadas ?? new List<PluggyTransacaoPreviaDto>())
                .Where(t => !string.IsNullOrWhiteSpace(t.Descricao) && t.Valor > 0m)
                .ToList();

            if (selecionadas.Count == 0)
            {
                return new PluggyImportarTransacoesResultadoDto
                {
                    Sucesso = false,
                    Mensagem = "Selecione pelo menos uma transação para importar."
                };
            }

            DateTime minData = selecionadas.Min(t => t.Data).Date.AddDays(-2);
            DateTime maxData = selecionadas.Max(t => t.Data).Date.AddDays(2);

            var existentes = await _financeiroDao.ListarPorPeriodoEVisaoAsync(visao, minData, maxData, somenteLeitura: true, ct);
            var assinaturasExistentes = existentes
                .Select(e => GerarAssinatura(e.Data, e.Valor, e.Descricao, e.Tipo, e.Dono))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var novosLancamentos = new List<Financeiro>();
            int ignoradas = 0;

            foreach (var item in selecionadas)
            {
                string dono = DonosValidos.Contains(item.Dono) ? item.Dono : visao;
                string tipo = item.Tipo == "Entrada" ? "Entrada" : "Despesa";
                string descricao = LimparDescricao(item.Descricao);
                string categoria = string.IsNullOrWhiteSpace(item.Categoria) ? "Outros" : item.Categoria.Trim();
                string pagamento = string.IsNullOrWhiteSpace(item.Pagamento) ? "Débito" : item.Pagamento.Trim();
                decimal valor = Math.Round(Math.Abs(item.Valor), 2);
                DateTime data = item.Data == default ? DateTime.Today : item.Data.Date;

                string assinatura = GerarAssinatura(data, valor, descricao, tipo, dono);
                if (!assinaturasExistentes.Add(assinatura))
                {
                    ignoradas++;
                    continue;
                }

                novosLancamentos.Add(new Financeiro
                {
                    Descricao = descricao,
                    Valor = valor,
                    Data = data,
                    Tipo = tipo,
                    Categoria = categoria,
                    Pagamento = pagamento,
                    Dono = dono
                });
            }

            if (novosLancamentos.Count > 0)
            {
                _financeiroDao.AdicionarVarios(novosLancamentos);
                await _financeiroDao.SalvarAlteracoesAsync(ct);
            }

            string msg = novosLancamentos.Count > 0
                ? $"{novosLancamentos.Count} {(novosLancamentos.Count == 1 ? "transação importada" : "transações importadas")} do Meu Pluggy" +
                  (ignoradas > 0 ? $" ({ignoradas} duplicadas ignoradas)." : ".")
                : "Todas as transações selecionadas já estavam lançadas no Controle de Gastos.";

            return new PluggyImportarTransacoesResultadoDto
            {
                Sucesso = true,
                Mensagem = msg,
                Importadas = novosLancamentos.Count,
                IgnoradasDuplicadas = ignoradas
            };
        }

        /// <summary>
        /// Rotina automática chamada pelo PluggyBackgroundService: busca compras confirmadas (POSTED)
        /// dos cartões de crédito de todas as conexões configuradas e lança no Financeiro sem duplicar.
        /// </summary>
        public async Task<PluggyImportarTransacoesResultadoDto> SincronizarCartaoAutomaticoAsync(CancellationToken ct = default)
        {
            DateTime hoje = DateTime.Today;
            DateTime inicioJanela = _config.UltimaSincronizacaoCartao.HasValue
                ? _config.UltimaSincronizacaoCartao.Value.Date.AddDays(-5)
                : hoje.AddDays(-35);

            // Garante sempre pelo menos 15 dias de retrospectiva (compras que demoraram a confirmar)
            if ((hoje - inicioJanela).TotalDays < 15)
            {
                inicioJanela = hoje.AddDays(-15);
            }

            var previa = await GerarPreviaTransacoesAsync(new PluggyPreviaTransacoesRequestDto
            {
                Visao = "Casal",
                DataInicio = inicioJanela,
                DataFim = hoje,
                IncluirCartao = true,
                IncluirContaBancaria = false,
                IncluirDespesas = true,
                IncluirEntradas = false,
                IgnorarPendentes = true
            }, ct);

            if (!previa.Sucesso)
            {
                return new PluggyImportarTransacoesResultadoDto
                {
                    Sucesso = false,
                    Mensagem = previa.Mensagem ?? "Falha ao consultar cartões no Meu Pluggy."
                };
            }

            var novas = previa.Transacoes.Where(t => !t.JaExiste).ToList();
            PluggyImportarTransacoesResultadoDto resultado;

            if (novas.Count > 0)
            {
                resultado = await ImportarTransacoesAsync(new PluggyImportarTransacoesRequestDto
                {
                    Visao = "Casal",
                    TransacoesSelecionadas = novas
                }, ct);
            }
            else
            {
                resultado = new PluggyImportarTransacoesResultadoDto
                {
                    Sucesso = true,
                    Mensagem = "Nenhuma nova compra no cartão de crédito.",
                    Importadas = 0,
                    IgnoradasDuplicadas = previa.Duplicadas
                };
            }

            await _config.RegistrarUltimaSincronizacaoCartaoAsync(DateTime.Now, resultado.Mensagem);
            return resultado;
        }

        private static bool EhPagamentoFatura(string descricao)
        {
            string u = descricao.ToUpperInvariant();
            return u.Contains("PAGAMENTO DE FATURA")
                || u.Contains("PAGAMENTO FATURA")
                || u.Contains("PGTO FATURA")
                || u.Contains("PAGAMENTO RECEBIDO");
        }

        private async Task<PluggyConexaoStatusDto> ConsultarStatusConexaoAsync(
            PluggyConexaoItem conexao,
            List<string> avisosConsentimento,
            CancellationToken ct)
        {
            var status = new PluggyConexaoStatusDto
            {
                ItemId = conexao.ItemId,
                Dono = conexao.Dono,
                Instituicao = "Instituição Pluggy"
            };

            try
            {
                var item = await _pluggy.ObterItemAsync(conexao.ItemId, ct);
                status.Instituicao = item.Connector?.Name ?? "Instituição Pluggy";
                status.Status = item.Status ?? "DESCONHECIDO";
                status.UltimaAtualizacao = item.LastUpdatedAt?.ToLocalTime();
                status.ConsentimentoExpiraEm = item.ConsentExpiresAt?.ToLocalTime();

                bool expirada = string.Equals(item.Error?.Code, "USER_AUTHORIZATION_EXPIRED", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(item.ExecutionStatus, "USER_AUTHORIZATION_EXPIRED", StringComparison.OrdinalIgnoreCase);

                status.AutorizacaoExpirada = expirada;
                status.Sucesso = !expirada;

                if (expirada)
                {
                    status.Mensagem = "Autorização expirada no Meu Pluggy. Renove em meu.pluggy.ai.";
                }
                else if (string.Equals(item.Status, "LOGIN_ERROR", StringComparison.OrdinalIgnoreCase))
                {
                    status.Sucesso = false;
                    status.Mensagem = item.Error?.Message ?? "Erro de autenticação na instituição.";
                }
                else
                {
                    status.Mensagem = "Conexão ativa";
                    if (status.ConsentimentoExpiraEm.HasValue)
                    {
                        var dias = (status.ConsentimentoExpiraEm.Value.Date - DateTime.Today).Days;
                        if (dias >= 0 && dias <= 30)
                        {
                            avisosConsentimento.Add(
                                $"O consentimento de {status.Instituicao} ({conexao.Dono}) vence em {dias} {(dias == 1 ? "dia" : "dias")} ({status.ConsentimentoExpiraEm.Value:dd/MM/yyyy}).");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                status.Sucesso = false;
                status.Status = "ERRO";
                status.Mensagem = ex.Message;
            }

            return status;
        }

        internal static string DeterminarTipoFinanceiro(PluggyTransactionDto tx, bool ehCartao, decimal valorBruto)
        {
            string tipoApi = (tx.Type ?? string.Empty).Trim().ToUpperInvariant();
            if (ehCartao)
            {
                // No cartão, DEBIT é compra; CREDIT costuma ser estorno/pagamento de fatura
                if (tipoApi == "CREDIT") return "Entrada";
                if (tipoApi == "DEBIT") return "Despesa";
                return valorBruto < 0 ? "Entrada" : "Despesa";
            }

            if (tipoApi == "CREDIT") return "Entrada";
            if (tipoApi == "DEBIT") return "Despesa";
            return valorBruto >= 0 ? "Entrada" : "Despesa";
        }

        internal static string DeterminarPagamento(PluggyTransactionDto tx, bool ehCartao, string descricao)
        {
            if (ehCartao) return "Cartão de Crédito";

            string op = (tx.OperationType ?? string.Empty).ToUpperInvariant();
            string desc = descricao.ToUpperInvariant();
            if (op.Contains("PIX") || desc.Contains("PIX")) return "Pix";
            if (op.Contains("BOLETO") || desc.Contains("BOLETO")) return "Boleto";
            if (op.Contains("TED") || op.Contains("DOC") || op.Contains("TRANSFER")) return "Transferência";
            return "Débito";
        }

        internal static string ClassificarCategoria(string? categoriaPluggy, string descricao, string tipoFinanceiro)
        {
            string texto = $"{categoriaPluggy} {descricao}".ToLowerInvariant();

            if (tipoFinanceiro == "Entrada")
            {
                if (texto.Contains("salário") || texto.Contains("salario") || texto.Contains("folha") || texto.Contains("salary"))
                    return "Salário";
                if (texto.Contains("dividendo") || texto.Contains("rendimento") || texto.Contains("juros") || texto.Contains("resgate") || texto.Contains("investment"))
                    return "Investimento";
                return "Outros";
            }

            if (texto.Contains("ifood") || texto.Contains("supermercado") || texto.Contains("mercado") || texto.Contains("padaria")
                || texto.Contains("restaurante") || texto.Contains("lanchonete") || texto.Contains("food") || texto.Contains("groceries")
                || texto.Contains("eating out") || texto.Contains("alimenta"))
                return "Alimentação";

            if (texto.Contains("uber") || texto.Contains("99app") || texto.Contains("posto") || texto.Contains("combust")
                || texto.Contains("estacionamento") || texto.Contains("pedagio") || texto.Contains("pedágio") || texto.Contains("transport"))
                return "Transporte";

            if (texto.Contains("farmacia") || texto.Contains("farmácia") || texto.Contains("drogaria") || texto.Contains("drogasil")
                || texto.Contains("raia") || texto.Contains("pharmacy"))
                return "Farmácia";

            if (texto.Contains("hospital") || texto.Contains("clinica") || texto.Contains("clínica") || texto.Contains("medico")
                || texto.Contains("médico") || texto.Contains("laborat") || texto.Contains("health"))
                return "Saúde";

            if (texto.Contains("aluguel") || texto.Contains("condominio") || texto.Contains("condomínio") || texto.Contains("energia")
                || texto.Contains("enel") || texto.Contains("sabesp") || texto.Contains("agua") || texto.Contains("água")
                || texto.Contains("internet") || texto.Contains("housing") || texto.Contains("utilities"))
                return "Moradia";

            if (texto.Contains("netflix") || texto.Contains("spotify") || texto.Contains("amazon prime") || texto.Contains("disney")
                || texto.Contains("youtube") || texto.Contains("icloud") || texto.Contains("assinatura") || texto.Contains("streaming"))
                return "Assinaturas";

            if (texto.Contains("cinema") || texto.Contains("ingresso") || texto.Contains("viagem") || texto.Contains("hotel")
                || texto.Contains("lazer") || texto.Contains("entertainment"))
                return "Lazer";

            if (texto.Contains("invest") || texto.Contains("corretora") || texto.Contains("tesouro") || texto.Contains("cdb"))
                return "Investimento";

            return "Outros";
        }

        private static string LimparDescricao(string? texto)
        {
            string s = (texto ?? "Transação Pluggy").Trim();
            while (s.Contains("  ")) s = s.Replace("  ", " ");
            return s.Length > 120 ? s[..120].Trim() : s;
        }

        private static string GerarAssinatura(DateTime data, decimal valor, string? descricao, string tipo, string dono)
        {
            string descNorm = LimparDescricao(descricao).ToUpperInvariant();
            return $"{data:yyyy-MM-dd}|{Math.Round(valor, 2):F2}|{tipo}|{dono}|{descNorm}";
        }

        private static string NormalizarVisao(string? visao) =>
            !string.IsNullOrWhiteSpace(visao) && DonosValidos.Contains(visao) ? visao : "Gabriel";
    }
}
