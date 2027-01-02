using Acoes_Fiis.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Acoes_Fiis.Services
{
    /// <summary>Regras puras (sem banco) de orçamento, fatura de cartão, vencimentos e reserva de emergência.</summary>
    public static class PlanejamentoFinanceiro
    {
        public static readonly string[] CategoriasDespesa =
        {
            "Moradia", "Alimentação", "Transporte", "Lazer", "Roupas/Shopping",
            "Estudos", "Eletrônicos", "Serviços", "Farmácia", "Outros"
        };

        public static readonly CultureInfo PtBr = new CultureInfo("pt-BR");

        public static DateTime DataNoMes(int ano, int mes, int dia) =>
            new DateTime(ano, mes, Math.Clamp(dia, 1, DateTime.DaysInMonth(ano, mes)));

        /// <summary>Despesas do mês que quitam a conta: a descrição do lançamento começa com a da conta ("Luz" ou "Luz - 11/2026").</summary>
        public static List<Financeiro> LancamentosDaConta(string? descricaoConta, IEnumerable<Financeiro> lancamentosDoMes)
        {
            if (string.IsNullOrWhiteSpace(descricaoConta)) return new List<Financeiro>();
            string alvo = descricaoConta.Trim();
            return lancamentosDoMes
                .Where(l => l.Tipo == "Despesa" && l.Descricao != null && l.Descricao.TrimStart().StartsWith(alvo, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        public static bool ContaPaga(string? descricaoConta, IEnumerable<Financeiro> lancamentosDoMes) =>
            LancamentosDaConta(descricaoConta, lancamentosDoMes).Count > 0;

        /// <summary>
        /// Lançamentos que quitam a conta fixa: os ligados a ela pelo id e, para os sem vínculo
        /// (digitados à mão), os cuja descrição começa com o nome da conta.
        /// </summary>
        public static List<Financeiro> LancamentosDaConta(ContaFixa conta, IEnumerable<Financeiro> lancamentosDoMes)
        {
            var doMes = lancamentosDoMes.ToList();
            var porId = doMes.Where(l => l.Tipo == "Despesa" && l.ContaFixaId == conta.Id).ToList();
            var porNome = LancamentosDaConta(conta.Descricao, doMes.Where(l => l.ContaFixaId == null));
            return porId.Concat(porNome).ToList();
        }

        public static bool ContaPaga(ContaFixa conta, IEnumerable<Financeiro> lancamentosDoMes) =>
            LancamentosDaConta(conta, lancamentosDoMes).Count > 0;

        // ---------- Parcelamentos ----------

        private static readonly System.Text.RegularExpressions.Regex SufixoParcela =
            new(@"\s*\(\d{1,3}/\d{1,3}\)\s*$", System.Text.RegularExpressions.RegexOptions.Compiled);

        /// <summary>"Geladeira (03/12)" vira "Geladeira".</summary>
        public static string DescricaoBase(string? descricao) => SufixoParcela.Replace(descricao ?? string.Empty, string.Empty).Trim();

        /// <summary>Compras parceladas que ainda têm parcelas com data posterior a hoje.</summary>
        public static List<ParcelamentoAtivo> Parcelamentos(IEnumerable<Financeiro> lancamentos, DateTime hoje)
        {
            return lancamentos
                .Where(l => l.GrupoParcelas.HasValue && l.Tipo == "Despesa")
                .GroupBy(l => l.GrupoParcelas!.Value)
                .Select(g =>
                {
                    var ordenadas = g.OrderBy(x => x.Data).ToList();
                    var futuras = ordenadas.Where(x => x.Data.Date > hoje.Date).ToList();
                    var primeira = ordenadas[0];
                    return new ParcelamentoAtivo
                    {
                        Grupo = g.Key,
                        Descricao = DescricaoBase(primeira.Descricao),
                        Pagamento = primeira.Pagamento,
                        Categoria = primeira.Categoria,
                        Dono = primeira.Dono,
                        Total = ordenadas.Count,
                        Pagas = ordenadas.Count - futuras.Count,
                        Restantes = futuras.Count,
                        ValorParcela = ordenadas[ordenadas.Count / 2].Valor,
                        ValorRestante = futuras.Sum(x => x.Valor),
                        ProximaData = futuras.Count > 0 ? futuras[0].Data : null,
                        UltimaData = ordenadas[^1].Data
                    };
                })
                .Where(p => p.Restantes > 0)
                .OrderBy(p => p.ProximaData)
                .ThenBy(p => p.Descricao)
                .ToList();
        }

        /// <summary>Quanto já está comprometido em parcelas, mês a mês, a partir do mês atual (até 12 meses).</summary>
        public static List<ComprometidoMes> ComprometidoPorMes(IEnumerable<Financeiro> lancamentos, DateTime hoje, int meses = 12)
        {
            var limite = new DateTime(hoje.Year, hoje.Month, 1).AddMonths(meses);
            return lancamentos
                .Where(l => l.GrupoParcelas.HasValue && l.Tipo == "Despesa" && l.Data.Date > hoje.Date && l.Data < limite)
                .GroupBy(l => new { l.Data.Year, l.Data.Month })
                .OrderBy(g => g.Key.Year).ThenBy(g => g.Key.Month)
                .Select(g => new ComprometidoMes { Ano = g.Key.Year, Mes = g.Key.Month, Valor = g.Sum(x => x.Valor) })
                .ToList();
        }

        // ---------- Comparativo por categoria ----------

        private static bool GastoDoDia(Financeiro l) =>
            l.Tipo == "Despesa" && l.Categoria != "Investimento"
            && !(l.Descricao ?? string.Empty).Contains("Financiamento", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Gasto do mês (ano/mes) por categoria frente à média dos <paramref name="mesesBase"/> meses anteriores
        /// (só conta meses que têm algum gasto). Vazio sem histórico.
        /// </summary>
        public static List<VariacaoCategoria> VariacaoCategorias(IEnumerable<Financeiro> lancamentos, int ano, int mes, int mesesBase = 3)
        {
            var inicioMes = new DateTime(ano, mes, 1);
            var inicioBase = inicioMes.AddMonths(-mesesBase);
            var gastos = lancamentos.Where(GastoDoDia).ToList();

            var anteriores = gastos.Where(l => l.Data >= inicioBase && l.Data < inicioMes).ToList();
            int mesesComDados = anteriores.Select(l => (l.Data.Year, l.Data.Month)).Distinct().Count();
            if (mesesComDados == 0) return new List<VariacaoCategoria>();

            string Cat(Financeiro l) => string.IsNullOrWhiteSpace(l.Categoria) ? "Outros" : l.Categoria!;
            var media = anteriores.GroupBy(Cat).ToDictionary(g => g.Key, g => g.Sum(x => x.Valor) / mesesComDados);
            var atual = gastos.Where(l => l.Data.Year == ano && l.Data.Month == mes)
                .GroupBy(Cat).ToDictionary(g => g.Key, g => g.Sum(x => x.Valor));

            return media.Keys.Union(atual.Keys)
                .Select(c => new VariacaoCategoria
                {
                    Categoria = c,
                    Atual = atual.TryGetValue(c, out var a) ? a : 0m,
                    Media = media.TryGetValue(c, out var m) ? m : 0m
                })
                .OrderByDescending(v => v.Diferenca)
                .ToList();
        }

        // ---------- Fechamento do mês ----------

        public static FechamentoMes Fechar(IEnumerable<Financeiro> lancamentos, IEnumerable<OrcamentoCategoria> tetos, int ano, int mes)
        {
            var todos = lancamentos.ToList();
            var doMes = todos.Where(l => l.Data.Year == ano && l.Data.Month == mes).ToList();
            var despesas = doMes.Where(l => l.Tipo == "Despesa").ToList();
            var anterior = new DateTime(ano, mes, 1).AddMonths(-1);
            var doAnterior = todos.Where(l => l.Data.Year == anterior.Year && l.Data.Month == anterior.Month).ToList();

            decimal GuardadoDe(List<Financeiro> ls) =>
                ls.Where(l => l.Tipo == "Entrada").Sum(l => l.Valor)
                - ls.Where(l => l.Tipo == "Despesa" && l.Categoria != "Investimento").Sum(l => l.Valor);

            return new FechamentoMes
            {
                Ano = ano,
                Mes = mes,
                Lancamentos = doMes.Count,
                Entradas = doMes.Where(l => l.Tipo == "Entrada").Sum(l => l.Valor),
                Gastos = despesas.Where(l => l.Categoria != "Investimento").Sum(l => l.Valor),
                Investido = despesas.Where(l => l.Categoria == "Investimento").Sum(l => l.Valor),
                GuardadoMesAnterior = doAnterior.Count > 0 ? GuardadoDe(doAnterior) : null,
                TopCategorias = despesas.Where(l => l.Categoria != "Investimento")
                    .GroupBy(l => string.IsNullOrWhiteSpace(l.Categoria) ? "Outros" : l.Categoria!)
                    .Select(g => new KeyValuePair<string, decimal>(g.Key, g.Sum(x => x.Valor)))
                    .OrderByDescending(kv => kv.Value).Take(6).ToList(),
                Orcamentos = Orcamento(doMes, tetos),
                Variacoes = VariacaoCategorias(todos, ano, mes),
                MaioresGastos = despesas.Where(l => l.Categoria != "Investimento").OrderByDescending(l => l.Valor).Take(5).ToList()
            };
        }

        /// <summary>Parcela do financiamento paga: descrição "Financiamento" ou despesa de Moradia com valor igual ao da parcela (±R$ 1).</summary>
        public static List<Financeiro> LancamentosDaParcela(IEnumerable<Financeiro> lancamentosDoMes, decimal valorParcela) =>
            lancamentosDoMes
                .Where(l => l.Tipo == "Despesa"
                    && ((l.Descricao ?? string.Empty).Contains("Financiamento", StringComparison.OrdinalIgnoreCase)
                        || (l.Categoria == "Moradia" && valorParcela > 0 && Math.Abs(l.Valor - valorParcela) <= 1m)))
                .ToList();

        // ---------- Orçamento ----------

        public static List<OrcamentoItem> Orcamento(IEnumerable<Financeiro> lancamentosDoMes, IEnumerable<OrcamentoCategoria> tetos)
        {
            var gastos = lancamentosDoMes
                .Where(l => l.Tipo == "Despesa")
                .GroupBy(l => string.IsNullOrWhiteSpace(l.Categoria) ? "Outros" : l.Categoria!)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Valor));

            return tetos
                .Where(t => t.ValorLimite > 0)
                .Select(t => new OrcamentoItem
                {
                    Categoria = t.Categoria,
                    Limite = t.ValorLimite,
                    Gasto = gastos.TryGetValue(t.Categoria, out var g) ? g : 0m
                })
                .OrderByDescending(o => o.Percentual)
                .ThenBy(o => o.Categoria)
                .ToList();
        }

        // ---------- Cartão de crédito ----------

        public static string NomeNoPagamento(string nomeCartao) => $"Cartão Crédito - {nomeCartao}";

        public static bool EhPagamentoCartaoCredito(string? pagamento)
        {
            if (string.IsNullOrWhiteSpace(pagamento)) return false;
            return pagamento.Contains("Cartão Crédito", StringComparison.OrdinalIgnoreCase)
                || pagamento.Contains("Cartão de Crédito", StringComparison.OrdinalIgnoreCase);
        }

        public static string? ExtrairNomeCartao(string? pagamento)
        {
            if (string.IsNullOrWhiteSpace(pagamento)) return null;
            const string prefixo = "Cartão Crédito - ";
            if (pagamento.StartsWith(prefixo, StringComparison.OrdinalIgnoreCase))
            {
                var nome = pagamento[prefixo.Length..].Trim();
                return nome.Length > 0 ? nome : null;
            }
            return null;
        }

        /// <summary>
        /// Calcula a data em que a compra no cartão será efetivamente paga (vencimento da fatura),
        /// garantindo que o saldo da Carteira/Financeiro só seja debitado no dia do pagamento.
        /// </summary>
        public static DateTime CalcularDataPagamentoCartao(DateTime dataCompra, int? diaFechamento, int? diaVencimento)
        {
            var compra = dataCompra.Date;
            if (!diaVencimento.HasValue || diaVencimento.Value < 1 || diaVencimento.Value > 31)
                return compra;

            int venc = diaVencimento.Value;

            if (diaFechamento.HasValue && diaFechamento.Value is >= 1 and <= 31)
            {
                int fech = diaFechamento.Value;
                var fechamentoMesCompra = DataNoMes(compra.Year, compra.Month, fech);
                var mesFechamento = compra <= fechamentoMesCompra
                    ? new DateTime(compra.Year, compra.Month, 1)
                    : new DateTime(compra.Year, compra.Month, 1).AddMonths(1);

                var mesVencimento = venc > fech ? mesFechamento : mesFechamento.AddMonths(1);
                return DataNoMes(mesVencimento.Year, mesVencimento.Month, venc);
            }

            // Sem dia de fechamento cadastrado: se o vencimento deste mês ainda não passou, cai neste mês;
            // se já passou (ex.: compra dia 02 e vencimento dia 01), cai automaticamente no mês que vem.
            var vencEsteMes = DataNoMes(compra.Year, compra.Month, venc);
            if (compra <= vencEsteMes)
                return vencEsteMes;

            var proximoMes = new DateTime(compra.Year, compra.Month, 1).AddMonths(1);
            return DataNoMes(proximoMes.Year, proximoMes.Month, venc);
        }

        /// <summary>Fatura que fecha no mês de <paramref name="mesFechamento"/> (compras de fechamento+1 do mês anterior até o fechamento, ou já lançadas na data de vencimento).</summary>
        private static FaturaCartao MontarFatura(CartaoCredito cartao, DateTime mesFechamento, string situacao, List<Financeiro> despesasDoCartao)
        {
            int fech = cartao.DiaFechamento ?? 31;
            var fechamento = DataNoMes(mesFechamento.Year, mesFechamento.Month, fech);
            var mesAnterior = mesFechamento.AddMonths(-1);
            var inicio = DataNoMes(mesAnterior.Year, mesAnterior.Month, fech).AddDays(1);

            DateTime? vencimento = null;
            DateTime? vencimentoAnterior = null;
            if (cartao.DiaVencimento is int v)
            {
                var mesVenc = v > fech ? mesFechamento : mesFechamento.AddMonths(1);
                vencimento = DataNoMes(mesVenc.Year, mesVenc.Month, v);

                var mesVencAnt = v > fech ? mesAnterior : mesFechamento;
                vencimentoAnterior = DataNoMes(mesVencAnt.Year, mesVencAnt.Month, v);
            }

            var itens = despesasDoCartao.Where(d =>
            {
                var dt = d.Data.Date;
                if (vencimento.HasValue && dt == vencimento.Value.Date) return true;
                if (vencimentoAnterior.HasValue && dt == vencimentoAnterior.Value.Date) return false;
                return dt >= inicio && dt <= fechamento;
            }).ToList();

            return new FaturaCartao
            {
                Situacao = situacao,
                Inicio = inicio,
                Fechamento = fechamento,
                Vencimento = vencimento,
                Total = itens.Sum(i => i.Valor),
                Itens = itens.Count
            };
        }

        public static ResumoCartao ResumirCartao(CartaoCredito cartao, IEnumerable<Financeiro> lancamentos, DateTime hoje)
        {
            string chave = NomeNoPagamento(cartao.Nome);
            var despesas = lancamentos
                .Where(l => l.Tipo == "Despesa" && string.Equals(l.Pagamento, chave, StringComparison.OrdinalIgnoreCase))
                .ToList();

            int fech = cartao.DiaFechamento ?? 31;
            var mesAtual = new DateTime(hoje.Year, hoje.Month, 1);
            if (DataNoMes(mesAtual.Year, mesAtual.Month, fech) < hoje.Date) mesAtual = mesAtual.AddMonths(1);

            var anterior = MontarFatura(cartao, mesAtual.AddMonths(-1), "Fechada", despesas);
            var atual = MontarFatura(cartao, mesAtual, "Aberta", despesas);
            var proxima = MontarFatura(cartao, mesAtual.AddMonths(1), "Próxima", despesas);

            bool anteriorPendente = anterior.Vencimento.HasValue && anterior.Vencimento.Value.Date >= hoje.Date;
            var inicioComprometido = anteriorPendente ? anterior.Inicio : atual.Inicio;

            return new ResumoCartao
            {
                Cartao = cartao,
                Anterior = anterior,
                Atual = atual,
                Proxima = proxima,
                Comprometido = despesas.Where(d => d.Data.Date >= inicioComprometido).Sum(d => d.Valor)
            };
        }

        // ---------- Vencimentos ----------

        public static List<VencimentoItem> Vencimentos(
            IEnumerable<ContaFixa> contas,
            IEnumerable<Financeiro> lancamentosMesAtual,
            IEnumerable<ResumoCartao> cartoes,
            IEnumerable<VencimentoItem> financiamento,
            DateTime hoje,
            int janelaDias = 30)
        {
            var itens = new List<VencimentoItem>();
            var limite = hoje.Date.AddDays(janelaDias);
            var doMes = lancamentosMesAtual.Where(l => l.Tipo == "Despesa").ToList();

            foreach (var conta in contas.Where(c => c.DiaVencimento.HasValue && !string.IsNullOrWhiteSpace(c.Descricao)))
            {
                bool pagaNoMes = ContaPaga(conta, doMes);

                var esteMes = DataNoMes(hoje.Year, hoje.Month, conta.DiaVencimento!.Value);
                if (!pagaNoMes)
                    itens.Add(new VencimentoItem { Descricao = conta.Descricao, Valor = conta.Valor, Data = esteMes, Tipo = "Conta" });

                var proximoMes = hoje.AddDays(1 - hoje.Day).AddMonths(1);
                var proxima = DataNoMes(proximoMes.Year, proximoMes.Month, conta.DiaVencimento.Value);
                if (proxima <= limite)
                    itens.Add(new VencimentoItem { Descricao = conta.Descricao, Valor = conta.Valor, Data = proxima, Tipo = "Conta" });
            }

            foreach (var c in cartoes)
            {
                foreach (var f in new[] { c.Anterior, c.Atual, c.Proxima })
                {
                    if (f.Total <= 0 || !f.Vencimento.HasValue) continue;
                    if (f.Vencimento.Value.Date < hoje.Date || f.Vencimento.Value.Date > limite) continue;
                    itens.Add(new VencimentoItem
                    {
                        Descricao = $"Fatura {c.Cartao.Nome} ({f.Situacao.ToLowerInvariant()})",
                        Valor = f.Total,
                        Data = f.Vencimento.Value,
                        Tipo = "Fatura"
                    });
                }
            }

            itens.AddRange(financiamento);

            return itens.OrderBy(i => i.Data).ThenBy(i => i.Descricao).ToList();
        }

        /// <summary>Parcelas do financiamento imobiliário no mês atual (se ainda não paga) e dentro da janela.</summary>
        public static List<VencimentoItem> VencimentosFinanciamento(
            IEnumerable<ParcelaProjecao> projecao,
            decimal fator,
            IEnumerable<Financeiro> lancamentosMesAtual,
            DateTime hoje,
            int janelaDias = 30)
        {
            var limite = hoje.Date.AddDays(janelaDias);
            var resultado = new List<VencimentoItem>();

            foreach (var p in projecao)
            {
                bool mesAtual = p.Data.Year == hoje.Year && p.Data.Month == hoje.Month;
                if (mesAtual && LancamentosDaParcela(lancamentosMesAtual, Math.Round(p.ValorParcela * fator, 2)).Count > 0) continue;
                if (p.Data.Date > limite) continue;
                if (!mesAtual && p.Data.Date < hoje.Date) continue;

                resultado.Add(new VencimentoItem
                {
                    Descricao = "Financiamento do apartamento",
                    Valor = Math.Round(p.ValorParcela * fator, 2),
                    Data = p.Data,
                    Tipo = "Financiamento"
                });
            }
            return resultado;
        }

        // ---------- Reserva de emergência ----------

        /// <summary>
        /// Média mensal das despesas dos últimos 6 meses fechados, sem parcela do financiamento
        /// (somada à parte) nem aportes em investimento.
        /// </summary>
        public static decimal CustoMensalMedio(IEnumerable<Financeiro> lancamentos, DateTime hoje)
        {
            var inicioMesAtual = new DateTime(hoje.Year, hoje.Month, 1);
            var inicioJanela = inicioMesAtual.AddMonths(-6);

            var meses = lancamentos
                .Where(l => l.Tipo == "Despesa"
                    && l.Data >= inicioJanela && l.Data < inicioMesAtual
                    && l.Categoria != "Investimento"
                    && !((l.Descricao ?? string.Empty).Contains("Financiamento")))
                .GroupBy(l => new { l.Data.Year, l.Data.Month })
                .Select(g => g.Sum(x => x.Valor))
                .ToList();

            return meses.Count > 0 ? meses.Average() : 0m;
        }

        /// <summary>Sobra média (entradas - saídas) dos últimos 6 meses fechados; nunca negativa.</summary>
        public static decimal SobraMediaMensal(IEnumerable<Financeiro> lancamentos, DateTime hoje)
        {
            var inicioMesAtual = new DateTime(hoje.Year, hoje.Month, 1);
            var inicioJanela = inicioMesAtual.AddMonths(-6);

            var sobras = lancamentos
                .Where(l => l.Data >= inicioJanela && l.Data < inicioMesAtual)
                .GroupBy(l => new { l.Data.Year, l.Data.Month })
                .Select(g => g.Where(x => x.Tipo == "Entrada").Sum(x => x.Valor) - g.Where(x => x.Tipo == "Despesa").Sum(x => x.Valor))
                .ToList();

            return sobras.Count > 0 ? Math.Max(0m, sobras.Average()) : 0m;
        }

        /// <summary>Saldo devedor aproximado do financiamento do veículo após os meses já decorridos.</summary>
        public static decimal SaldoVeiculo(Veiculo v, DateTime hoje)
        {
            if (v.Status != StatusVeiculo.Ativo || v.PrazoMeses <= 0) return 0m;

            decimal principal = v.ValorFinanciado;
            if (principal <= 0) return 0m;

            var inicio = v.DataCompra ?? v.DataCriacao;
            int decorridos = (hoje.Year - inicio.Year) * 12 + hoje.Month - inicio.Month;
            decorridos = Math.Clamp(decorridos, 0, v.PrazoMeses);

            double n = v.PrazoMeses;
            double k = decorridos;
            double i = (double)v.TaxaJurosMensal / 100.0;
            double p = (double)principal;

            double saldo;
            if (v.TipoSistema == SistemaAmortizacao.SAC)
                saldo = p * (1 - k / n);
            else if (i <= 0)
                saldo = p * (1 - k / n);
            else
            {
                double pmt = p * i / (1 - Math.Pow(1 + i, -n));
                saldo = p * Math.Pow(1 + i, k) - pmt * (Math.Pow(1 + i, k) - 1) / i;
            }

            return (decimal)Math.Max(0, Math.Round(saldo, 2));
        }
    }
}
