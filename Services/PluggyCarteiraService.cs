using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Acoes_Fiis.DAOs.Interfaces;
using Acoes_Fiis.Data;
using Acoes_Fiis.DTOs.Pluggy;
using Acoes_Fiis.Models;

namespace Acoes_Fiis.Services
{
    /// <summary>
    /// Orquestra a leitura de investimentos do Meu Pluggy, classificacao para o dominio da Carteira
    /// (Acao, Fii, Geral/ETF/BDR, RendaFixa), previa de diferencas e sincronizacao via DAOs.
    /// </summary>
    public class PluggyCarteiraService
    {
        private static readonly Regex RegexTickerB3 = new(
            @"\b([A-Z]{4}(?:11|34|35|39|3|4|5|6))F?\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex RegexFracionarioB3 = new(
            @"^([A-Z]{4}(?:11|34|35|39|3|4|5|6))F$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex RegexTickerSimples = new(
            @"^[A-Z0-9]{3,12}$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly string[] DonosValidos = { "Gabriel", "Ela", "Casal" };

        private readonly ICarteiraDao _carteiraDao;
        private readonly IAtivoReferenciaDao _ativoRefDao;
        private readonly PluggyService _pluggy;
        private readonly ConfiguracaoPluggy _config;

        public PluggyCarteiraService(
            ICarteiraDao carteiraDao,
            IAtivoReferenciaDao ativoRefDao,
            PluggyService pluggy,
            ConfiguracaoPluggy config)
        {
            _carteiraDao = carteiraDao;
            _ativoRefDao = ativoRefDao;
            _pluggy = pluggy;
            _config = config;
        }

        public PluggyStatusCarteiraDto ObterStatusParaView(string visao)
        {
            var conexoesVisao = _config.ObterConexoesParaVisao(visao);
            return new PluggyStatusCarteiraDto
            {
                TemCredenciais = _config.TemCredenciais,
                TemCredenciaisGabriel = _config.TemCredenciaisGabriel,
                TemCredenciaisEla = _config.TemCredenciaisEla,
                ProntoParaVisao = _config.EstaProntoParaVisao(visao),
                QuantidadeConexoesVisao = conexoesVisao.Count,
                ClientId = _config.ClientId,
                ClientIdEla = _config.ClientIdEla,
                BaseUrl = _config.BaseUrl,
                ItensGabrielTexto = string.Join("\n", _config.ObterItemIdsDiretos("Gabriel")),
                ItensElaTexto = string.Join("\n", _config.ObterItemIdsDiretos("Ela")),
                ItensCasalTexto = string.Join("\n", _config.ObterItemIdsDiretos("Casal")),
                UltimaSincronizacao = _config.UltimaSincronizacao,
                AutoCarteiraAtiva = _config.SincronizacaoAutomaticaCarteiraAtiva,
                IntervaloDiasCarteira = _config.IntervaloDiasCarteira
            };
        }

        public async Task<(bool Sucesso, string Mensagem, List<PluggyConexaoStatusDto> Conexoes)> TestarConexoesAsync(
            string visao,
            CancellationToken ct = default)
        {
            var listaStatus = new List<PluggyConexaoStatusDto>();

            try
            {
                if (visao == "Ela")
                {
                    await _pluggy.ObterApiKeyAsync(forcarRenovacao: true, ct, dono: "Ela");
                }
                else if (visao == "Gabriel")
                {
                    await _pluggy.ObterApiKeyAsync(forcarRenovacao: true, ct, dono: "Gabriel");
                }
                else
                {
                    if (_config.TemCredenciaisGabriel)
                        await _pluggy.ObterApiKeyAsync(forcarRenovacao: true, ct, dono: "Gabriel");

                    if (_config.TemCredenciaisEla)
                        await _pluggy.ObterApiKeyAsync(forcarRenovacao: true, ct, dono: "Ela");

                    if (!_config.TemCredenciaisGabriel && !_config.TemCredenciaisEla)
                        await _pluggy.ObterApiKeyAsync(forcarRenovacao: true, ct, dono: "Casal");
                }
            }
            catch (Exception ex)
            {
                return (false, ex.Message, listaStatus);
            }

            var conexoes = _config.ObterConexoesParaVisao(visao);
            if (conexoes.Count == 0)
            {
                conexoes = _config.ObterConexoesParaVisao("Casal");
            }

            if (conexoes.Count == 0)
            {
                return (true, "Autenticação com o Meu Pluggy bem-sucedida! Agora adicione pelo menos um Item ID para puxar seus ativos.", listaStatus);
            }

            foreach (var conexao in conexoes)
            {
                listaStatus.Add(await ConsultarStatusConexaoAsync(conexao, ct));
            }

            int ok = listaStatus.Count(c => c.Sucesso && !c.AutorizacaoExpirada);
            int expiradas = listaStatus.Count(c => c.AutorizacaoExpirada);
            int falhas = listaStatus.Count(c => !c.Sucesso);

            if (falhas == 0 && expiradas == 0)
            {
                return (true, $"Conexão validada com sucesso ({ok} {(ok == 1 ? "instituição ativa" : "instituições ativas")}).", listaStatus);
            }

            string resumo = $"Autenticação OK. Ativas: {ok}";
            if (expiradas > 0) resumo += $", expiradas: {expiradas}";
            if (falhas > 0) resumo += $", com erro: {falhas}";
            return (ok > 0, resumo + ".", listaStatus);
        }

        public async Task<PluggyPreviaResultadoDto> GerarPreviaAsync(
            PluggyPreviaRequestDto request,
            CancellationToken ct = default)
        {
            var resultado = new PluggyPreviaResultadoDto();
            string visao = NormalizarVisao(request.Visao);

            if (!_config.TemCredenciais)
            {
                resultado.Sucesso = false;
                resultado.Mensagem = "Configure o Client ID e o Client Secret do Meu Pluggy na aba Configurar API.";
                return resultado;
            }

            var conexoes = _config.ObterConexoesParaVisao(visao);
            if (conexoes.Count == 0)
            {
                resultado.Sucesso = false;
                resultado.Mensagem = $"Nenhum Item ID do Meu Pluggy está cadastrado para a visão {visao}. Adicione o Item ID da sua corretora na aba Configurar API.";
                return resultado;
            }

            // Carrega tabelas de referencia e carteira atual via DAOs
            var tickersAcoes = await _ativoRefDao.ListarTickersAcoesAsync(ct);
            var tickersFiis = await _ativoRefDao.ListarTickersFiisAsync(ct);
            var geraisPorTicker = await _ativoRefDao.ListarClassesAtivosGeraisAsync(ct);
            var parametro = await _carteiraDao.ObterParametroAtualAsync(somenteLeitura: true, ct);
            decimal cdiAnual = parametro?.CdiAnual > 0 ? parametro.CdiAnual : 10.50m;
            var carteiraAtual = await _carteiraDao.ListarPorVisaoAsync(visao, somenteLeitura: true, ct);

            var agregados = new Dictionary<string, AcumuladorAtivo>(StringComparer.OrdinalIgnoreCase);
            int ignorados = 0;

            foreach (var conexao in conexoes)
            {
                var statusConexao = await ConsultarStatusConexaoAsync(conexao, ct);
                resultado.Conexoes.Add(statusConexao);

                if (!statusConexao.Sucesso || statusConexao.AutorizacaoExpirada)
                {
                    continue;
                }

                try
                {
                    var investimentos = await _pluggy.ListarInvestimentosAsync(conexao.ItemId, null, ct, conexao.Dono);

                    foreach (var inv in investimentos)
                    {
                        if (string.Equals(inv.Status, "TOTAL_WITHDRAWAL", StringComparison.OrdinalIgnoreCase))
                        {
                            ignorados++;
                            continue;
                        }

                        var classificado = ClassificarInvestimento(inv, tickersAcoes, tickersFiis, geraisPorTicker, cdiAnual);
                        if (classificado == null)
                        {
                            ignorados++;
                            continue;
                        }

                        if (!DeveIncluirCategoria(classificado.TipoAtivo, request))
                        {
                            ignorados++;
                            continue;
                        }

                        string chave = $"{conexao.Dono}|{classificado.TipoAtivo}|{classificado.Ticker}";
                        if (!agregados.TryGetValue(chave, out var acum))
                        {
                            acum = new AcumuladorAtivo
                            {
                                Ticker = classificado.Ticker,
                                Nome = classificado.Nome,
                                TipoAtivo = classificado.TipoAtivo,
                                ClasseAtivo = classificado.ClasseAtivo,
                                SubtipoPluggy = classificado.SubtipoPluggy,
                                Dono = conexao.Dono,
                                Moeda = classificado.Moeda,
                                TaxaRentabilidade = classificado.TaxaRentabilidade
                            };
                            agregados[chave] = acum;
                        }

                        acum.QuantidadeBruta += classificado.Quantidade;
                        acum.SaldoTotal += classificado.Saldo;
                        acum.ValorOriginalTotal += classificado.ValorOriginal;
                        if (classificado.ValorOriginal > 0) acum.TemValorOriginal = true;
                        if (classificado.PrecoUnitario > 0)
                        {
                            acum.SomaPrecoPonderado += classificado.PrecoUnitario * classificado.Quantidade;
                            acum.QtdComPreco += classificado.Quantidade;
                        }
                        if (!acum.TaxaRentabilidade.HasValue && classificado.TaxaRentabilidade.HasValue)
                        {
                            acum.TaxaRentabilidade = classificado.TaxaRentabilidade;
                        }
                    }
                }
                catch (Exception ex)
                {
                    statusConexao.Sucesso = false;
                    statusConexao.Mensagem = ex.Message;
                }
            }

            foreach (var acum in agregados.Values)
            {
                bool ehRf = acum.TipoAtivo == "RendaFixa";
                int qtdFinal = ehRf ? 1 : (int)Math.Round(acum.QuantidadeBruta, MidpointRounding.AwayFromZero);
                if (qtdFinal <= 0)
                {
                    ignorados++;
                    continue;
                }

                decimal precoAtual = ehRf
                    ? Math.Round(acum.SaldoTotal, 2)
                    : acum.QtdComPreco > 0
                        ? Math.Round(acum.SomaPrecoPonderado / acum.QtdComPreco, 2)
                        : Math.Round(acum.SaldoTotal / qtdFinal, 2);

                decimal precoMedioPluggy = ehRf
                    ? Math.Round(acum.SaldoTotal, 2)
                    : acum.TemValorOriginal && acum.ValorOriginalTotal > 0
                        ? Math.Round(acum.ValorOriginalTotal / qtdFinal, 2)
                        : precoAtual;

                var existente = carteiraAtual.FirstOrDefault(c =>
                    string.Equals(c.Ticker, acum.Ticker, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(c.Dono, acum.Dono, StringComparison.OrdinalIgnoreCase));

                string acao;
                if (existente == null)
                {
                    acao = "Novo";
                }
                else if (ehRf)
                {
                    acao = Math.Abs(existente.PrecoMedio - Math.Round(acum.SaldoTotal, 2)) >= 0.01m
                        ? "Atualizar"
                        : "Igual";
                }
                else
                {
                    acao = existente.Quantidade != qtdFinal ? "Atualizar" : "Igual";
                }

                resultado.Ativos.Add(new PluggyAtivoPreviaDto
                {
                    Ticker = acum.Ticker,
                    Nome = acum.Nome,
                    TipoAtivo = acum.TipoAtivo,
                    ClasseAtivo = acum.ClasseAtivo,
                    SubtipoPluggy = acum.SubtipoPluggy,
                    Dono = acum.Dono,
                    Moeda = acum.Moeda,
                    QuantidadeAtual = existente?.Quantidade ?? 0,
                    QuantidadePluggy = qtdFinal,
                    PrecoMedioAtual = existente?.PrecoMedio ?? 0m,
                    PrecoMedioPluggy = precoMedioPluggy,
                    TemPrecoMedioPluggy = acum.TemValorOriginal && acum.ValorOriginalTotal > 0,
                    PrecoAtualPluggy = precoAtual,
                    SaldoPluggy = Math.Round(acum.SaldoTotal, 2),
                    TaxaRentabilidadePluggy = acum.TaxaRentabilidade,
                    AcaoSugerida = acao,
                    Selecionado = acao != "Igual"
                });
            }

            resultado.Ativos = resultado.Ativos
                .OrderBy(a => a.TipoAtivo == "Acao" ? 0 : a.TipoAtivo == "Fii" ? 1 : a.TipoAtivo == "Geral" ? 2 : 3)
                .ThenBy(a => a.AcaoSugerida == "Novo" ? 0 : a.AcaoSugerida == "Atualizar" ? 1 : 2)
                .ThenBy(a => a.Ticker, StringComparer.OrdinalIgnoreCase)
                .ToList();

            resultado.TotalIgnorados = ignorados;

            bool algumaConexaoOk = resultado.Conexoes.Any(c => c.Sucesso && !c.AutorizacaoExpirada);
            resultado.Sucesso = algumaConexaoOk;

            if (!algumaConexaoOk)
            {
                var primeiroErro = resultado.Conexoes.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c.Mensagem))?.Mensagem;
                resultado.Mensagem = primeiroErro ?? "Não foi possível consultar nenhuma conexão do Meu Pluggy.";
            }
            else if (resultado.Ativos.Count == 0)
            {
                resultado.Mensagem = "Conexão concluída, mas nenhum ativo ativo foi encontrado nos filtros selecionados.";
            }
            else
            {
                resultado.Mensagem = $"{resultado.Ativos.Count} {(resultado.Ativos.Count == 1 ? "ativo encontrado" : "ativos encontrados")} no Meu Pluggy ({resultado.Novos} novos, {resultado.Atualizaveis} para atualizar, {resultado.Iguais} já sincronizados).";
            }

            return resultado;
        }

        public async Task<PluggySincronizarResultadoDto> AplicarSincronizacaoAsync(
            PluggySincronizarRequestDto request,
            CancellationToken ct = default)
        {
            string visao = NormalizarVisao(request.Visao);
            List<PluggyAtivoPreviaDto> ativosParaAplicar;
            bool podeRemoverAusentes = request.RemoverAusentes;

            if (request.AtivosSelecionados != null && request.AtivosSelecionados.Count > 0)
            {
                ativosParaAplicar = request.AtivosSelecionados
                    .Where(a => !string.IsNullOrWhiteSpace(a.Ticker) && a.QuantidadePluggy > 0)
                    .ToList();
            }
            else
            {
                var previa = await GerarPreviaAsync(new PluggyPreviaRequestDto
                {
                    Visao = visao,
                    IncluirAcoes = request.IncluirAcoes,
                    IncluirFiis = request.IncluirFiis,
                    IncluirEtfsBdrs = request.IncluirEtfsBdrs,
                    IncluirRendaFixa = request.IncluirRendaFixa
                }, ct);

                if (!previa.Sucesso)
                {
                    return new PluggySincronizarResultadoDto
                    {
                        Sucesso = false,
                        Mensagem = previa.Mensagem ?? "Falha ao consultar investimentos no Meu Pluggy."
                    };
                }

                // Se houve erro em alguma conexao, nao remove ativos ausentes para evitar perda acidental
                if (previa.Conexoes.Any(c => !c.Sucesso || c.AutorizacaoExpirada))
                {
                    podeRemoverAusentes = false;
                }

                ativosParaAplicar = previa.Ativos;
            }

            if (ativosParaAplicar.Count == 0)
            {
                return new PluggySincronizarResultadoDto
                {
                    Sucesso = false,
                    Mensagem = "Nenhum ativo selecionado para importar na carteira."
                };
            }

            var carteiraBanco = await _carteiraDao.ListarTodosAsync(somenteLeitura: false, ct);
            var acoesBanco = await _ativoRefDao.ListarAcoesAsync(somenteLeitura: false, ct);
            var fiisBanco = await _ativoRefDao.ListarFiisAsync(somenteLeitura: false, ct);
            var geraisBanco = await _ativoRefDao.ListarAtivosGeraisAsync(somenteLeitura: false, ct);

            var agora = DateTime.Now;
            var res = new PluggySincronizarResultadoDto { Sucesso = true };
            var chavesSincronizadas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var donosTocados = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var tiposTocados = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var item in ativosParaAplicar)
            {
                string ticker = item.Ticker.Trim().ToUpperInvariant();
                string dono = DonosValidos.Contains(item.Dono) ? item.Dono : visao;
                string tipoAtivo = NormalizarTipoAtivo(item.TipoAtivo);

                donosTocados.Add(dono);
                tiposTocados.Add(tipoAtivo);
                chavesSincronizadas.Add($"{dono}|{tipoAtivo}|{ticker}");

                // 1. Atualiza ou cria registro de referencia de cotacao (Recomendacao / RecomendacaoFii / AtivosGerais)
                if (AtualizarTabelaReferencia(item, ticker, tipoAtivo, agora, acoesBanco, fiisBanco, geraisBanco))
                {
                    res.CotacoesAtualizadas++;
                }

                // 2. Atualiza ou cria registro na Carteira
                var existente = carteiraBanco.FirstOrDefault(c =>
                    string.Equals(c.Ticker, ticker, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(c.Dono, dono, StringComparison.OrdinalIgnoreCase));

                if (existente == null)
                {
                    decimal pmInicial = tipoAtivo == "RendaFixa"
                        ? Math.Round(item.SaldoPluggy > 0 ? item.SaldoPluggy : item.PrecoAtualPluggy, 2)
                        : Math.Round(item.PrecoMedioPluggy > 0 ? item.PrecoMedioPluggy : item.PrecoAtualPluggy, 2);

                    var novo = new Carteira
                    {
                        Ticker = ticker,
                        Quantidade = tipoAtivo == "RendaFixa" ? 1 : item.QuantidadePluggy,
                        PrecoMedio = pmInicial,
                        TipoAtivo = tipoAtivo,
                        Setor = string.IsNullOrWhiteSpace(item.ClasseAtivo) ? "Pluggy" : item.ClasseAtivo,
                        DataCompra = agora,
                        TaxaRentabilidade = item.TaxaRentabilidadePluggy,
                        Dono = dono
                    };

                    _carteiraDao.Adicionar(novo);
                    carteiraBanco.Add(novo);
                    res.Inseridos++;
                }
                else
                {
                    bool mudou = false;

                    if (tipoAtivo == "RendaFixa")
                    {
                        decimal saldo = Math.Round(item.SaldoPluggy > 0 ? item.SaldoPluggy : item.PrecoAtualPluggy, 2);
                        if (existente.PrecoMedio != saldo)
                        {
                            existente.PrecoMedio = saldo;
                            mudou = true;
                        }
                        if (existente.Quantidade != 1)
                        {
                            existente.Quantidade = 1;
                            mudou = true;
                        }
                        if (item.TaxaRentabilidadePluggy.HasValue && item.TaxaRentabilidadePluggy.Value > 0
                            && existente.TaxaRentabilidade != item.TaxaRentabilidadePluggy)
                        {
                            existente.TaxaRentabilidade = item.TaxaRentabilidadePluggy;
                            mudou = true;
                        }
                    }
                    else
                    {
                        if (existente.Quantidade != item.QuantidadePluggy)
                        {
                            existente.Quantidade = item.QuantidadePluggy;
                            mudou = true;
                        }

                        if (request.AtualizarPrecoMedioExistente
                            && item.TemPrecoMedioPluggy
                            && item.PrecoMedioPluggy > 0
                            && existente.PrecoMedio != Math.Round(item.PrecoMedioPluggy, 2))
                        {
                            existente.PrecoMedio = Math.Round(item.PrecoMedioPluggy, 2);
                            mudou = true;
                        }
                    }

                    if (mudou)
                    {
                        res.Atualizados++;
                    }
                }
            }

            if (podeRemoverAusentes && chavesSincronizadas.Count > 0)
            {
                var paraRemover = carteiraBanco
                    .Where(c =>
                        donosTocados.Contains(c.Dono)
                        && tiposTocados.Contains(c.TipoAtivo ?? string.Empty)
                        && !chavesSincronizadas.Contains($"{c.Dono}|{c.TipoAtivo}|{c.Ticker}"))
                    .ToList();

                if (paraRemover.Count > 0)
                {
                    _carteiraDao.RemoverVarios(paraRemover);
                    res.Removidos = paraRemover.Count;
                }
            }

            await _carteiraDao.SalvarAlteracoesAsync(ct);
            await _config.RegistrarUltimaSincronizacaoAsync(agora);

            var partes = new List<string>();
            if (res.Inseridos > 0) partes.Add($"{res.Inseridos} {(res.Inseridos == 1 ? "novo" : "novos")}");
            if (res.Atualizados > 0) partes.Add($"{res.Atualizados} {(res.Atualizados == 1 ? "atualizado" : "atualizados")}");
            if (res.Removidos > 0) partes.Add($"{res.Removidos} {(res.Removidos == 1 ? "removido" : "removidos")}");
            if (res.CotacoesAtualizadas > 0) partes.Add($"{res.CotacoesAtualizadas} {(res.CotacoesAtualizadas == 1 ? "cotação atualizada" : "cotações atualizadas")}");

            res.Mensagem = partes.Count > 0
                ? $"Carteira sincronizada com o Meu Pluggy: {string.Join(", ", partes)}."
                : "Carteira já estava sincronizada com o Meu Pluggy.";

            return res;
        }

        private bool AtualizarTabelaReferencia(
            PluggyAtivoPreviaDto item,
            string ticker,
            string tipoAtivo,
            DateTime agora,
            List<Recomendacao> acoesBanco,
            List<RecomendacaoFii> fiisBanco,
            List<AtivoGeral> geraisBanco)
        {
            decimal preco = Math.Round(item.PrecoAtualPluggy, 2);

            if (tipoAtivo == "Acao")
            {
                var acao = acoesBanco.FirstOrDefault(x => string.Equals(x.Ticker, ticker, StringComparison.OrdinalIgnoreCase));
                if (acao == null)
                {
                    acao = new Recomendacao
                    {
                        Ticker = ticker,
                        Nome = string.IsNullOrWhiteSpace(item.Nome) ? ticker : item.Nome,
                        Setor = "Pluggy",
                        TipoAtivo = "Acao",
                        TipoAcao = "Pluggy",
                        PrecoAtual = preco,
                        DataAtualizacao = agora
                    };
                    _ativoRefDao.AdicionarAcao(acao);
                    acoesBanco.Add(acao);
                    return preco > 0;
                }

                if (preco > 0 && acao.PrecoAtual != preco)
                {
                    acao.PrecoAtual = preco;
                    acao.DataAtualizacao = agora;
                    return true;
                }
            }
            else if (tipoAtivo == "Fii")
            {
                var fii = fiisBanco.FirstOrDefault(x => string.Equals(x.Ticker, ticker, StringComparison.OrdinalIgnoreCase));
                if (fii == null)
                {
                    fii = new RecomendacaoFii
                    {
                        Ticker = ticker,
                        PrecoAtual = preco,
                        TipoFii = "Pluggy",
                        Segmento = "Pluggy",
                        DataAtualizacao = agora
                    };
                    _ativoRefDao.AdicionarFii(fii);
                    fiisBanco.Add(fii);
                    return preco > 0;
                }

                if (preco > 0 && fii.PrecoAtual != preco)
                {
                    fii.PrecoAtual = preco;
                    fii.DataAtualizacao = agora;
                    return true;
                }
            }
            else if (tipoAtivo == "Geral")
            {
                var geral = geraisBanco.FirstOrDefault(x => string.Equals(x.Ticker, ticker, StringComparison.OrdinalIgnoreCase));
                if (geral == null)
                {
                    geral = new AtivoGeral
                    {
                        Ticker = ticker,
                        Nome = string.IsNullOrWhiteSpace(item.Nome) ? ticker : item.Nome,
                        PrecoAtual = preco,
                        ClasseAtivo = string.IsNullOrWhiteSpace(item.ClasseAtivo) ? "Outros" : item.ClasseAtivo,
                        Moeda = string.IsNullOrWhiteSpace(item.Moeda) ? "BRL" : item.Moeda,
                        DataAtualizacao = agora
                    };
                    _ativoRefDao.AdicionarAtivoGeral(geral);
                    geraisBanco.Add(geral);
                    return preco > 0;
                }

                if (preco > 0 && geral.PrecoAtual != preco)
                {
                    geral.PrecoAtual = preco;
                    geral.DataAtualizacao = agora;
                    return true;
                }
            }

            return false;
        }

        private async Task<PluggyConexaoStatusDto> ConsultarStatusConexaoAsync(PluggyConexaoItem conexao, CancellationToken ct)
        {
            var status = new PluggyConexaoStatusDto
            {
                ItemId = conexao.ItemId,
                Dono = conexao.Dono,
                Instituicao = "Instituição Pluggy"
            };

            try
            {
                var item = await _pluggy.ObterItemAsync(conexao.ItemId, ct, conexao.Dono);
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
                    status.Mensagem = "Autorização expirada no Meu Pluggy. Renove o consentimento em meu.pluggy.ai.";
                }
                else if (string.Equals(item.Status, "LOGIN_ERROR", StringComparison.OrdinalIgnoreCase))
                {
                    status.Sucesso = false;
                    status.Mensagem = item.Error?.Message ?? "Erro de autenticação na instituição. Verifique no Meu Pluggy.";
                }
                else
                {
                    status.Mensagem = "Conexão ativa";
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

        internal static InvestimentoClassificado? ClassificarInvestimento(
            PluggyInvestmentDto inv,
            HashSet<string> tickersAcoes,
            HashSet<string> tickersFiis,
            Dictionary<string, string> geraisPorTicker,
            decimal cdiAnual)
        {
            string type = (inv.Type ?? string.Empty).Trim().ToUpperInvariant();
            string subtype = (inv.Subtype ?? string.Empty).Trim().ToUpperInvariant();
            string moeda = string.IsNullOrWhiteSpace(inv.CurrencyCode) ? "BRL" : inv.CurrencyCode.Trim().ToUpperInvariant();

            if (type == "FIXED_INCOME")
            {
                decimal saldoRf = inv.Balance ?? inv.Amount ?? 0m;
                if (saldoRf <= 0m) return null;

                string titulo = MontarNomeRendaFixa(inv);
                decimal? taxaAnual = CalcularTaxaAnualRendaFixa(inv, cdiAnual);

                return new InvestimentoClassificado
                {
                    Ticker = titulo,
                    Nome = inv.Name?.Trim() ?? titulo,
                    TipoAtivo = "RendaFixa",
                    ClasseAtivo = string.IsNullOrWhiteSpace(subtype) ? "Renda Fixa" : subtype,
                    SubtipoPluggy = $"{type}/{subtype}".TrimEnd('/'),
                    Moeda = moeda,
                    Quantidade = 1m,
                    PrecoUnitario = saldoRf,
                    Saldo = saldoRf,
                    ValorOriginal = inv.AmountOriginal ?? saldoRf,
                    TaxaRentabilidade = taxaAnual
                };
            }

            // Ignora derivativos/opcoes e previdencia/fundos tradicionais sem ticker negociado em bolsa
            if (subtype is "DERIVATIVES" or "OPTION" || type is "SECURITY" or "COE" or "MUTUAL_FUND")
            {
                return null;
            }

            string? ticker = ExtrairTicker(inv.Code, inv.Name);
            if (string.IsNullOrWhiteSpace(ticker))
            {
                return null;
            }

            decimal saldo = inv.Balance ?? inv.Amount ?? 0m;
            decimal precoUnit = inv.Value ?? 0m;
            decimal qtd = inv.Quantity ?? 0m;

            if (qtd <= 0m && saldo > 0m && precoUnit > 0m)
            {
                qtd = saldo / precoUnit;
            }

            if (qtd <= 0m) return null;

            if (precoUnit <= 0m && saldo > 0m)
            {
                precoUnit = saldo / qtd;
            }

            if (saldo <= 0m && precoUnit > 0m)
            {
                saldo = qtd * precoUnit;
            }

            var (tipoAtivo, classeAtivo) = MapearCategoriaVariavel(ticker, type, subtype, tickersAcoes, tickersFiis, geraisPorTicker);

            return new InvestimentoClassificado
            {
                Ticker = ticker,
                Nome = string.IsNullOrWhiteSpace(inv.Name) ? ticker : inv.Name.Trim(),
                TipoAtivo = tipoAtivo,
                ClasseAtivo = classeAtivo,
                SubtipoPluggy = string.IsNullOrWhiteSpace(subtype) ? type : $"{type}/{subtype}",
                Moeda = moeda,
                Quantidade = qtd,
                PrecoUnitario = precoUnit,
                Saldo = saldo,
                ValorOriginal = inv.AmountOriginal ?? 0m
            };
        }

        private static (string TipoAtivo, string ClasseAtivo) MapearCategoriaVariavel(
            string ticker,
            string type,
            string subtype,
            HashSet<string> tickersAcoes,
            HashSet<string> tickersFiis,
            Dictionary<string, string> geraisPorTicker)
        {
            // 1. Respeita a classificacao ja cadastrada nas tabelas do sistema
            if (tickersFiis.Contains(ticker)) return ("Fii", "FII");
            if (tickersAcoes.Contains(ticker)) return ("Acao", "Ação");
            if (geraisPorTicker.TryGetValue(ticker, out var classeExistente))
            {
                return ("Geral", string.IsNullOrWhiteSpace(classeExistente) ? "Outros" : classeExistente);
            }

            // 2. Classificacao oficial da API Pluggy (type / subtype)
            if (subtype == "REAL_ESTATE_FUND") return ("Fii", "FII");
            if (subtype == "STOCK") return ("Acao", "Ação");
            if (subtype == "BDR") return ("Geral", "BDR");
            if (type == "ETF" || subtype == "ETF") return ("Geral", "ETF");

            // 3. Heuristica padrao B3 quando a corretora nao informa subtype
            if (ticker.EndsWith("34") || ticker.EndsWith("35") || ticker.EndsWith("39"))
                return ("Geral", "BDR");

            if (ticker.EndsWith("11"))
                return ("Fii", "FII");

            if (ticker.EndsWith("3") || ticker.EndsWith("4") || ticker.EndsWith("5") || ticker.EndsWith("6"))
                return ("Acao", "Ação");

            return ("Geral", "Outros");
        }

        internal static string? ExtrairTicker(string? code, string? name)
        {
            string candidato = (code ?? string.Empty).Trim().ToUpperInvariant();
            if (candidato.EndsWith(".SA")) candidato = candidato[..^3];

            if (!string.IsNullOrWhiteSpace(candidato))
            {
                var frac = RegexFracionarioB3.Match(candidato);
                if (frac.Success) return frac.Groups[1].Value;

                // Evita tratar CNPJ (ex.: 12.345.678/0001-00) como ticker
                if (!candidato.Contains('/') && !candidato.Contains('.') && RegexTickerSimples.IsMatch(candidato))
                {
                    return candidato;
                }

                var matchCode = RegexTickerB3.Match(candidato);
                if (matchCode.Success) return matchCode.Groups[1].Value.ToUpperInvariant();
            }

            if (!string.IsNullOrWhiteSpace(name))
            {
                var matchName = RegexTickerB3.Match(name.ToUpperInvariant());
                if (matchName.Success) return matchName.Groups[1].Value.ToUpperInvariant();
            }

            return null;
        }

        private static string MontarNomeRendaFixa(PluggyInvestmentDto inv)
        {
            string nome = (inv.Name ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(nome))
            {
                nome = $"{inv.Subtype ?? "Renda Fixa"} {inv.Issuer ?? inv.Code}".Trim();
            }

            return nome.Length > 60 ? nome[..60].Trim() : nome;
        }

        private static decimal? CalcularTaxaAnualRendaFixa(PluggyInvestmentDto inv, decimal cdiAnual)
        {
            string rateType = (inv.RateType ?? string.Empty).Trim().ToUpperInvariant();
            decimal taxaFixa = inv.FixedAnnualRate ?? 0m;
            decimal rate = inv.Rate ?? 0m;

            if (rateType is "CDI" or "SELIC")
            {
                decimal parteIndexada = rate > 0 ? cdiAnual * (rate / 100m) : cdiAnual;
                return Math.Round(parteIndexada + taxaFixa, 2);
            }

            if (taxaFixa > 0) return Math.Round(taxaFixa, 2);
            if (rate > 0 && rate <= 40m) return Math.Round(rate, 2);
            if (inv.AnnualRate.HasValue && inv.AnnualRate.Value > 0) return Math.Round(inv.AnnualRate.Value, 2);
            return null;
        }

        private static bool DeveIncluirCategoria(string tipoAtivo, PluggyPreviaRequestDto request)
        {
            return tipoAtivo switch
            {
                "Acao" => request.IncluirAcoes,
                "Fii" => request.IncluirFiis,
                "Geral" => request.IncluirEtfsBdrs,
                "RendaFixa" => request.IncluirRendaFixa,
                _ => false
            };
        }

        private static string NormalizarVisao(string? visao)
        {
            return DonosValidos.Contains(visao) ? visao! : "Gabriel";
        }

        private static string NormalizarTipoAtivo(string? tipo)
        {
            return tipo switch
            {
                "Acao" or "Fii" or "Geral" or "RendaFixa" => tipo,
                _ => "Geral"
            };
        }

        internal class InvestimentoClassificado
        {
            public string Ticker { get; set; } = string.Empty;
            public string Nome { get; set; } = string.Empty;
            public string TipoAtivo { get; set; } = "Acao";
            public string ClasseAtivo { get; set; } = "Ação";
            public string SubtipoPluggy { get; set; } = string.Empty;
            public string Moeda { get; set; } = "BRL";
            public decimal Quantidade { get; set; }
            public decimal PrecoUnitario { get; set; }
            public decimal Saldo { get; set; }
            public decimal ValorOriginal { get; set; }
            public decimal? TaxaRentabilidade { get; set; }
        }

        private class AcumuladorAtivo
        {
            public string Ticker { get; set; } = string.Empty;
            public string Nome { get; set; } = string.Empty;
            public string TipoAtivo { get; set; } = "Acao";
            public string ClasseAtivo { get; set; } = "Ação";
            public string SubtipoPluggy { get; set; } = string.Empty;
            public string Dono { get; set; } = "Gabriel";
            public string Moeda { get; set; } = "BRL";
            public decimal QuantidadeBruta { get; set; }
            public decimal SaldoTotal { get; set; }
            public decimal ValorOriginalTotal { get; set; }
            public bool TemValorOriginal { get; set; }
            public decimal SomaPrecoPonderado { get; set; }
            public decimal QtdComPreco { get; set; }
            public decimal? TaxaRentabilidade { get; set; }
        }
    }
}
