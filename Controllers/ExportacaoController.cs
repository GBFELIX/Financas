using Acoes_Fiis.Data;
using Acoes_Fiis.Models;
using Acoes_Fiis.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace Acoes_Fiis.Controllers
{
    public class ExportacaoController : Controller
    {
        private static readonly string[] VisoesValidas = { "Gabriel", "Ela", "Casal" };
        private const string TipoXlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

        private readonly Acoes_FiisContext _context;
        private readonly PainelService _painel;
        private readonly FinanciamentoService _financiamento;

        public ExportacaoController(Acoes_FiisContext context, PainelService painel, FinanciamentoService financiamento)
        {
            _context = context;
            _painel = painel;
            _financiamento = financiamento;
        }

        private static string NomeDono(string? dono) => dono == "Ela" ? "Suely" : dono == "Casal" ? "Casal" : (dono ?? "Gabriel");

        public async Task<IActionResult> Excel(string visao)
        {
            visao = VisoesValidas.Contains(visao) ? visao : "Gabriel";
            bool individual = visao != "Casal";
            var hoje = DateTime.Today;
            var pt = PlanejamentoFinanceiro.PtBr;

            var painel = await _painel.MontarAsync(visao);

            var queryFinanceiro = _context.Financeiro.AsNoTracking().AsQueryable();
            var queryCarteira = _context.Carteira.AsNoTracking().AsQueryable();
            var queryContas = _context.ContasFixas.AsNoTracking().AsQueryable();
            var queryFinanciamento = _context.Financiamentos.AsNoTracking().Include(f => f.AportesPontuais).AsQueryable();
            if (individual)
            {
                queryFinanceiro = queryFinanceiro.Where(x => x.Dono == visao || x.Dono == "Casal");
                queryCarteira = queryCarteira.Where(x => x.Dono == visao || x.Dono == "Casal");
                queryContas = queryContas.Where(x => x.Dono == visao || x.Dono == "Casal");
                queryFinanciamento = queryFinanciamento.Where(x => x.Dono == visao || x.Dono == "Casal");
            }

            var lancamentos = (await queryFinanceiro.ToListAsync()).OrderByDescending(l => l.Data).ThenBy(l => l.Descricao).ToList();
            var carteira = await queryCarteira.OrderBy(c => c.TipoAtivo).ThenBy(c => c.Ticker).ToListAsync();
            var contas = await queryContas.OrderBy(c => c.DiaVencimento ?? 99).ThenBy(c => c.Descricao).ToListAsync();
            var financiamento = await queryFinanciamento.FirstOrDefaultAsync();

            var precosAcoes = (await _context.Recomendacao.AsNoTracking().Select(x => new { x.Ticker, x.PrecoAtual }).ToListAsync())
                .GroupBy(x => x.Ticker).ToDictionary(g => g.Key, g => g.First().PrecoAtual);
            var precosFiis = (await _context.RecomendacaoFii.AsNoTracking().Select(x => new { x.Ticker, x.PrecoAtual }).ToListAsync())
                .GroupBy(x => x.Ticker).ToDictionary(g => g.Key, g => g.First().PrecoAtual);
            var precosGerais = (await _context.AtivosGerais.AsNoTracking().Select(x => new { x.Ticker, x.PrecoAtual }).ToListAsync())
                .GroupBy(x => x.Ticker).ToDictionary(g => g.Key, g => g.First().PrecoAtual);

            var xlsx = new Xlsx();
            MontarResumo(xlsx.Adicionar("Resumo"), painel, visao, hoje);
            MontarLancamentos(xlsx.Adicionar("Lançamentos"), lancamentos);
            MontarMensal(xlsx.Adicionar("Mensal"), lancamentos);
            MontarCategorias(xlsx.Adicionar("Por categoria"), lancamentos, painel);
            MontarCarteira(xlsx.Adicionar("Carteira"), carteira, precosAcoes, precosFiis, precosGerais);
            MontarOrcamento(xlsx.Adicionar("Orçamento"), painel, pt, hoje);
            MontarContasECartoes(xlsx.Adicionar("Contas e cartões"), contas, painel);
            if (financiamento != null)
                MontarFinanciamento(xlsx.Adicionar("Financiamento"), _financiamento.GerarSimulacao(financiamento));

            string arquivo = $"Financas_{visao}_{hoje:yyyyMMdd}.xlsx";
            return File(xlsx.Gerar(), TipoXlsx, arquivo);
        }

        // ---------------- Abas ----------------

        private static void MontarResumo(Planilha p, PainelViewModel v, string visao, DateTime hoje)
        {
            p.CorAba = "FF1E3A8A";
            p.Colunas(38, 20, 4, 46);
            p.Linha(Celula.T($"Resumo financeiro — {NomeDono(visao)}", Fmt.Titulo));
            p.Linha(Celula.T($"Gerado em {hoje:dd/MM/yyyy}. As fórmulas recalculam se você alterar os valores.", Fmt.Subtitulo));
            p.EmBranco();

            p.Linha(Celula.H("Ativos"), Celula.H("Valor"));
            int iniAtivos = p.ProximaLinha;
            p.Linha(Celula.T("Ações / Cripto"), Celula.M(v.Acoes));
            p.Linha(Celula.T("FIIs"), Celula.M(v.Fiis));
            p.Linha(Celula.T("Renda Fixa"), Celula.M(v.RendaFixa));
            p.Linha(Celula.T("Caixa (saldo em conta)"), Celula.M(Math.Max(0, v.Caixa)));
            p.Linha(Celula.T("Imóvel"), Celula.M(v.Imovel));
            p.Linha(Celula.T("Veículo"), Celula.M(v.Veiculo));
            int fimAtivos = p.ProximaLinha - 1;
            int linhaTotalAtivos = p.ProximaLinha;
            p.Linha(Celula.T("Total de ativos", Fmt.TotalTexto), Celula.F($"SUM(B{iniAtivos}:B{fimAtivos})", Fmt.TotalMoeda));
            p.EmBranco();

            p.Linha(Celula.H("Dívidas"), Celula.H("Valor"));
            int iniDividas = p.ProximaLinha;
            p.Linha(Celula.T("Financiamento do imóvel"), Celula.M(v.DividaImovel));
            p.Linha(Celula.T("Financiamento do veículo"), Celula.M(v.DividaVeiculo));
            p.Linha(Celula.T("Saldo negativo em conta"), Celula.M(Math.Max(0, -v.Caixa)));
            int fimDividas = p.ProximaLinha - 1;
            int linhaTotalDividas = p.ProximaLinha;
            p.Linha(Celula.T("Total de dívidas", Fmt.TotalTexto), Celula.F($"SUM(B{iniDividas}:B{fimDividas})", Fmt.TotalMoeda));
            p.EmBranco();

            p.Linha(Celula.T("PATRIMÔNIO LÍQUIDO", Fmt.TotalTexto), Celula.F($"B{linhaTotalAtivos}-B{linhaTotalDividas}", Fmt.TotalMoeda));
            p.EmBranco();

            p.Linha(Celula.H("Indicadores"), Celula.H("Valor"));
            p.Linha(Celula.T("Entradas do mês"), Celula.M(v.EntradasMes));
            p.Linha(Celula.T("Saídas do mês"), Celula.M(v.SaidasMes));
            p.Linha(Celula.T("Taxa de poupança do mês"), Celula.P(v.TaxaPoupancaMes));
            p.Linha(Celula.T("Taxa de poupança (média 12 meses)"), Celula.P(v.TaxaPoupanca12m));
            p.Linha(Celula.T("Custo mensal de vida"), Celula.M(v.CustoMensal));
            p.Linha(Celula.T("Liquidez (caixa + renda fixa)"), Celula.M(v.Liquidez));
            p.Linha(Celula.T("Reserva de emergência (meses)"), Celula.M(v.MesesReserva, Fmt.Decimal));
        }

        private static void MontarLancamentos(Planilha p, List<Financeiro> lancamentos)
        {
            p.CorAba = "FF198754";
            p.Colunas(13, 42, 11, 18, 26, 11, 16);
            p.LinhasCongeladas = 1;
            p.Linha(Celula.H("Data"), Celula.H("Descrição"), Celula.H("Tipo"), Celula.H("Categoria"), Celula.H("Pagamento"), Celula.H("Dono"), Celula.H("Valor"));

            foreach (var l in lancamentos)
            {
                p.Linha(
                    Celula.D(l.Data),
                    Celula.T(l.Descricao),
                    Celula.T(l.Tipo == "Despesa" ? "Saída" : l.Tipo, Fmt.TextoCentro),
                    Celula.T(string.IsNullOrWhiteSpace(l.Categoria) ? "Outros" : l.Categoria),
                    Celula.T(l.Pagamento),
                    Celula.T(NomeDono(l.Dono), Fmt.TextoCentro),
                    Celula.M(l.Tipo == "Despesa" ? -l.Valor : l.Valor));
            }

            int ultima = p.ProximaLinha - 1;
            p.Filtro(1, ultima, 7);
            p.Linha(Celula.T("Total (respeita o filtro)", Fmt.TotalTexto), Celula.Vazia(Fmt.TotalTexto), Celula.Vazia(Fmt.TotalTexto), Celula.Vazia(Fmt.TotalTexto),
                Celula.Vazia(Fmt.TotalTexto), Celula.Vazia(Fmt.TotalTexto), Celula.F($"SUBTOTAL(109,G2:G{Math.Max(2, ultima)})", Fmt.TotalMoeda));
        }

        private static void MontarMensal(Planilha p, List<Financeiro> lancamentos)
        {
            p.CorAba = "FF0DCAF0";
            p.Colunas(14, 18, 18, 18, 14);
            p.LinhasCongeladas = 1;
            p.Linha(Celula.H("Mês"), Celula.H("Entradas"), Celula.H("Saídas"), Celula.H("Sobra"), Celula.H("Poupança"));

            var meses = lancamentos
                .GroupBy(l => new { l.Data.Year, l.Data.Month })
                .OrderBy(g => g.Key.Year).ThenBy(g => g.Key.Month)
                .ToList();

            foreach (var g in meses)
            {
                int linha = p.ProximaLinha;
                p.Linha(
                    Celula.T($"{g.Key.Month:D2}/{g.Key.Year}", Fmt.TextoCentro),
                    Celula.M(g.Where(x => x.Tipo == "Entrada").Sum(x => x.Valor)),
                    Celula.M(g.Where(x => x.Tipo == "Despesa").Sum(x => x.Valor)),
                    Celula.F($"B{linha}-C{linha}"),
                    Celula.F($"IF(B{linha}>0,D{linha}/B{linha},0)", Fmt.Percentual));
            }

            if (meses.Count == 0) return;
            int ini = 2, fim = p.ProximaLinha - 1, tot = p.ProximaLinha;
            p.Filtro(1, fim, 5);
            p.Linha(
                Celula.T("Total", Fmt.TotalTexto),
                Celula.F($"SUM(B{ini}:B{fim})", Fmt.TotalMoeda),
                Celula.F($"SUM(C{ini}:C{fim})", Fmt.TotalMoeda),
                Celula.F($"B{tot}-C{tot}", Fmt.TotalMoeda),
                Celula.F($"IF(B{tot}>0,D{tot}/B{tot},0)", Fmt.TotalPercentual));
        }

        private static void MontarCategorias(Planilha p, List<Financeiro> lancamentos, PainelViewModel painel)
        {
            p.CorAba = "FFDC3545";
            var meses = painel.Meses;
            var larguras = new List<double> { 22 };
            larguras.AddRange(meses.Select(_ => 12.0));
            larguras.Add(16);
            p.Colunas(larguras.ToArray());
            p.LinhasCongeladas = 1;

            var cabecalho = new List<Celula> { Celula.H("Categoria (saídas)") };
            cabecalho.AddRange(meses.Select(m => Celula.H($"{m.Mes:D2}/{m.Ano}")));
            cabecalho.Add(Celula.H("Total 12 meses"));
            p.Linha(cabecalho.ToArray());

            var despesas = lancamentos.Where(l => l.Tipo == "Despesa").ToList();
            var categorias = despesas
                .GroupBy(l => string.IsNullOrWhiteSpace(l.Categoria) ? "Outros" : l.Categoria!)
                .Select(g => new
                {
                    Nome = g.Key,
                    Total = g.Where(x => meses.Any(m => m.Ano == x.Data.Year && m.Mes == x.Data.Month)).Sum(x => x.Valor),
                    Itens = g.ToList()
                })
                .OrderByDescending(c => c.Total)
                .ToList();

            int colTotal = meses.Count + 2;
            foreach (var c in categorias)
            {
                int linha = p.ProximaLinha;
                var celulas = new List<Celula> { Celula.T(c.Nome, Fmt.TextoNegrito) };
                celulas.AddRange(meses.Select(m => Celula.M(c.Itens.Where(x => x.Data.Year == m.Ano && x.Data.Month == m.Mes).Sum(x => x.Valor))));
                celulas.Add(Celula.F($"SUM(B{linha}:{Xlsx.Coluna(colTotal - 1)}{linha})", Fmt.MoedaNegrito));
                p.Linha(celulas.ToArray());
            }

            if (categorias.Count == 0) return;
            int fim = p.ProximaLinha - 1;
            var total = new List<Celula> { Celula.T("Total", Fmt.TotalTexto) };
            for (int col = 2; col <= colTotal; col++)
                total.Add(Celula.F($"SUM({Xlsx.Coluna(col)}2:{Xlsx.Coluna(col)}{fim})", Fmt.TotalMoeda));
            p.Linha(total.ToArray());
        }

        private static void MontarCarteira(Planilha p, List<Carteira> itens,
            Dictionary<string, decimal> acoes, Dictionary<string, decimal> fiis, Dictionary<string, decimal> gerais)
        {
            p.CorAba = "FF6F42C1";
            p.Colunas(14, 12, 10, 16, 16, 16, 16, 16, 12, 11);
            p.LinhasCongeladas = 1;
            p.Linha(Celula.H("Ticker"), Celula.H("Tipo"), Celula.H("Qtde"), Celula.H("Preço médio"), Celula.H("Preço atual"),
                Celula.H("Custo"), Celula.H("Valor atual"), Celula.H("Resultado"), Celula.H("%"), Celula.H("Dono"));

            foreach (var item in itens)
            {
                int linha = p.ProximaLinha;
                bool btc = item.Ticker != null && item.Ticker.Contains("BTC");
                decimal preco = item.PrecoMedio;
                switch (item.TipoAtivo)
                {
                    case "Acao": if (acoes.TryGetValue(item.Ticker, out var pa) && pa > 0) preco = pa; break;
                    case "Fii": if (fiis.TryGetValue(item.Ticker, out var pf) && pf > 0) preco = pf; break;
                    case "Geral": if (gerais.TryGetValue(item.Ticker ?? string.Empty, out var pg) && pg > 0) preco = pg; break;
                }

                string tipo = item.TipoAtivo switch { "Acao" => "Ação", "Fii" => "FII", "RendaFixa" => "Renda Fixa", "Geral" => "Cripto/BDR", _ => item.TipoAtivo ?? "" };

                // BTC é guardado como valor total da posição em PrecoMedio (mesma regra da tela de Carteira)
                var custo = btc ? Celula.M(item.PrecoMedio) : Celula.F($"C{linha}*D{linha}");
                var valorAtual = btc ? Celula.M(item.PrecoMedio) : Celula.F($"C{linha}*E{linha}");

                p.Linha(
                    Celula.T(item.Ticker, Fmt.TextoNegrito),
                    Celula.T(tipo, Fmt.TextoCentro),
                    Celula.N(item.Quantidade),
                    Celula.M(item.PrecoMedio),
                    Celula.M(preco),
                    custo,
                    valorAtual,
                    Celula.F($"G{linha}-F{linha}"),
                    Celula.F($"IF(F{linha}>0,H{linha}/F{linha},0)", Fmt.Percentual),
                    Celula.T(NomeDono(item.Dono), Fmt.TextoCentro));
            }

            if (itens.Count == 0) return;
            int fim = p.ProximaLinha - 1, tot = p.ProximaLinha;
            p.Filtro(1, fim, 10);
            p.Linha(
                Celula.T("Total", Fmt.TotalTexto), Celula.Vazia(Fmt.TotalTexto), Celula.Vazia(Fmt.TotalTexto), Celula.Vazia(Fmt.TotalTexto), Celula.Vazia(Fmt.TotalTexto),
                Celula.F($"SUBTOTAL(109,F2:F{fim})", Fmt.TotalMoeda),
                Celula.F($"SUBTOTAL(109,G2:G{fim})", Fmt.TotalMoeda),
                Celula.F($"G{tot}-F{tot}", Fmt.TotalMoeda),
                Celula.F($"IF(F{tot}>0,H{tot}/F{tot},0)", Fmt.TotalPercentual),
                Celula.Vazia(Fmt.TotalTexto));
        }

        private static void MontarOrcamento(Planilha p, PainelViewModel painel, CultureInfo pt, DateTime hoje)
        {
            p.CorAba = "FFFFC107";
            p.Colunas(24, 16, 16, 16, 14);
            p.Linha(Celula.T($"Orçamento — {pt.TextInfo.ToTitleCase(pt.DateTimeFormat.GetMonthName(hoje.Month))} de {hoje.Year}", Fmt.Titulo));
            p.EmBranco();
            p.Linha(Celula.H("Categoria"), Celula.H("Teto"), Celula.H("Gasto no mês"), Celula.H("Restante"), Celula.H("% usado"));

            int ini = p.ProximaLinha;
            foreach (var o in painel.Orcamentos.OrderBy(o => o.Categoria))
            {
                int linha = p.ProximaLinha;
                p.Linha(
                    Celula.T(o.Categoria, Fmt.TextoNegrito),
                    Celula.M(o.Limite),
                    Celula.M(o.Gasto),
                    Celula.F($"B{linha}-C{linha}"),
                    Celula.F($"IF(B{linha}>0,C{linha}/B{linha},0)", Fmt.Percentual));
            }

            if (painel.Orcamentos.Count == 0)
            {
                p.Linha(Celula.T("Nenhum teto definido. Defina em Controle > Orçamento do mês > Tetos.", Fmt.Subtitulo));
                return;
            }

            int fim = p.ProximaLinha - 1, tot = p.ProximaLinha;
            p.Linha(
                Celula.T("Total", Fmt.TotalTexto),
                Celula.F($"SUM(B{ini}:B{fim})", Fmt.TotalMoeda),
                Celula.F($"SUM(C{ini}:C{fim})", Fmt.TotalMoeda),
                Celula.F($"B{tot}-C{tot}", Fmt.TotalMoeda),
                Celula.F($"IF(B{tot}>0,C{tot}/B{tot},0)", Fmt.TotalPercentual));
        }

        private static void MontarContasECartoes(Planilha p, List<ContaFixa> contas, PainelViewModel painel)
        {
            p.CorAba = "FF0D6EFD";
            p.Colunas(30, 18, 14, 16, 16, 16, 18, 18);

            p.Linha(Celula.T("Contas fixas", Fmt.Titulo));
            p.EmBranco();
            p.Linha(Celula.H("Descrição"), Celula.H("Categoria"), Celula.H("Vence dia"), Celula.H("Valor"), Celula.H("Dono"));
            int ini = p.ProximaLinha;
            foreach (var c in contas)
            {
                p.Linha(
                    Celula.T(c.Descricao, Fmt.TextoNegrito),
                    Celula.T(c.Categoria),
                    c.DiaVencimento.HasValue ? Celula.N(c.DiaVencimento.Value, Fmt.Inteiro) : Celula.T("—", Fmt.TextoCentro),
                    Celula.M(c.Valor),
                    Celula.T(NomeDono(c.Dono), Fmt.TextoCentro));
            }
            if (contas.Count > 0)
            {
                int fim = p.ProximaLinha - 1;
                p.Linha(Celula.T("Total mensal", Fmt.TotalTexto), Celula.Vazia(Fmt.TotalTexto), Celula.Vazia(Fmt.TotalTexto),
                    Celula.F($"SUM(D{ini}:D{fim})", Fmt.TotalMoeda), Celula.Vazia(Fmt.TotalTexto));
            }

            p.EmBranco();
            p.Linha(Celula.T("Cartões de crédito", Fmt.Titulo));
            p.EmBranco();
            p.Linha(Celula.H("Cartão"), Celula.H("Fecha dia"), Celula.H("Vence dia"), Celula.H("Limite"),
                Celula.H("Fatura aberta"), Celula.H("Próxima fatura"), Celula.H("Comprometido"), Celula.H("Limite disponível"));
            foreach (var c in painel.Cartoes)
            {
                int linha = p.ProximaLinha;
                p.Linha(
                    Celula.T(c.Cartao.Nome, Fmt.TextoNegrito),
                    c.Cartao.DiaFechamento.HasValue ? Celula.N(c.Cartao.DiaFechamento.Value) : Celula.T("—", Fmt.TextoCentro),
                    c.Cartao.DiaVencimento.HasValue ? Celula.N(c.Cartao.DiaVencimento.Value) : Celula.T("—", Fmt.TextoCentro),
                    c.Cartao.Limite.HasValue ? Celula.M(c.Cartao.Limite.Value) : Celula.T("—", Fmt.TextoCentro),
                    Celula.M(c.Atual.Total),
                    Celula.M(c.Proxima.Total),
                    Celula.M(c.Comprometido),
                    c.Cartao.Limite.HasValue ? Celula.F($"D{linha}-G{linha}") : Celula.T("—", Fmt.TextoCentro));
            }
        }

        private static void MontarFinanciamento(Planilha p, List<ParcelaProjecao> projecao)
        {
            p.CorAba = "FFFD7E14";
            p.Colunas(8, 14, 16, 16, 16, 18);
            p.LinhasCongeladas = 1;
            p.Linha(Celula.H("Parcela"), Celula.H("Vencimento"), Celula.H("Valor"), Celula.H("Juros"), Celula.H("Amortização"), Celula.H("Saldo devedor"));

            foreach (var parcela in projecao)
            {
                p.Linha(
                    Celula.N(parcela.Numero),
                    Celula.D(parcela.Data),
                    Celula.M(parcela.ValorParcela),
                    Celula.M(parcela.Juros),
                    Celula.M(parcela.Amortizacao),
                    Celula.M(parcela.SaldoDevedorRestante));
            }

            if (projecao.Count == 0) return;
            int fim = p.ProximaLinha - 1;
            p.Linha(Celula.T("Total", Fmt.TotalTexto), Celula.Vazia(Fmt.TotalTexto),
                Celula.F($"SUM(C2:C{fim})", Fmt.TotalMoeda),
                Celula.F($"SUM(D2:D{fim})", Fmt.TotalMoeda),
                Celula.F($"SUM(E2:E{fim})", Fmt.TotalMoeda),
                Celula.Vazia(Fmt.TotalTexto));
        }
    }
}
