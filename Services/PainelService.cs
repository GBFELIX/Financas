using Acoes_Fiis.Data;
using Acoes_Fiis.DTOs.Carteira;
using Acoes_Fiis.Models;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Acoes_Fiis.Services
{
    public class PainelViewModel
    {
        public string Visao { get; set; } = "Gabriel";

        // Ativos
        public decimal Acoes { get; set; }
        public decimal Fiis { get; set; }
        public decimal RendaFixa { get; set; }
        public decimal Caixa { get; set; }
        public decimal Imovel { get; set; }
        public decimal Veiculo { get; set; }

        // Dívidas
        public decimal DividaImovel { get; set; }
        public decimal DividaVeiculo { get; set; }

        public decimal Ativos => Acoes + Fiis + RendaFixa + Math.Max(0, Caixa) + Imovel + Veiculo;
        public decimal Dividas => DividaImovel + DividaVeiculo + Math.Max(0, -Caixa);
        public decimal PatrimonioLiquido => Ativos - Dividas;
        public decimal Investido => Acoes + Fiis + RendaFixa;

        // Fluxo
        public decimal EntradasMes { get; set; }
        public decimal SaidasMes { get; set; }
        public decimal TaxaPoupancaMes => EntradasMes > 0 ? Math.Round((EntradasMes - SaidasMes) / EntradasMes * 100m, 1) : 0m;
        public decimal TaxaPoupanca12m { get; set; }
        public List<ResumoMesViewModel> Meses { get; set; } = new();

        // Evolução do patrimônio (histórico salvo pela tela de Carteira)
        public List<string> EvolucaoLabels { get; set; } = new();
        public List<decimal> EvolucaoValores { get; set; } = new();

        // Reserva de emergência
        public decimal CustoMensal { get; set; }
        public decimal Liquidez => Math.Max(0m, RendaFixa + Caixa);
        public decimal MesesReserva => CustoMensal > 0 ? Math.Round(Liquidez / CustoMensal, 1) : 0m;

        public List<OrcamentoItem> Orcamentos { get; set; } = new();
        public List<ResumoCartao> Cartoes { get; set; } = new();
        public List<VencimentoItem> Vencimentos { get; set; } = new();
        public List<VariacaoCategoria> Variacoes { get; set; } = new();
    }

    public class PainelService
    {
        private readonly Acoes_FiisContext _context;
        private readonly FinanciamentoService _financiamento;

        public PainelService(Acoes_FiisContext context, FinanciamentoService financiamento)
        {
            _context = context;
            _financiamento = financiamento;
        }

        public async Task<PainelViewModel> MontarAsync(string visao)
        {
            var hoje = DateTime.Today;
            bool individual = visao == "Gabriel" || visao == "Ela";
            var vm = new PainelViewModel { Visao = visao };

            var queryCarteira = _context.Carteira.AsNoTracking().AsQueryable();
            var queryFinanceiro = _context.Financeiro.AsNoTracking().AsQueryable();
            var queryContas = _context.ContasFixas.AsNoTracking().AsQueryable();
            var queryFinanciamento = _context.Financiamentos.AsNoTracking().Include(f => f.AportesPontuais).AsQueryable();

            if (individual)
            {
                queryCarteira = queryCarteira.Where(x => x.Dono == visao || x.Dono == "Casal");
                queryFinanceiro = queryFinanceiro.Where(x => x.Dono == visao || x.Dono == "Casal");
                queryContas = queryContas.Where(x => x.Dono == visao || x.Dono == "Casal");
                queryFinanciamento = queryFinanciamento.Where(x => x.Dono == visao || x.Dono == "Casal");
            }

            var itens = await queryCarteira.ToListAsync();
            var lancamentos = await queryFinanceiro.ToListAsync();
            var contas = await queryContas.ToListAsync();
            var financiamento = await queryFinanciamento.FirstOrDefaultAsync();

            // ----- Carteira a preço de mercado -----
            var precosAcoes = (await _context.Recomendacao.AsNoTracking().Select(x => new { x.Ticker, x.PrecoAtual }).ToListAsync())
                .GroupBy(x => x.Ticker).ToDictionary(g => g.Key, g => g.First().PrecoAtual);
            var precosFiis = (await _context.RecomendacaoFii.AsNoTracking().Select(x => new { x.Ticker, x.PrecoAtual }).ToListAsync())
                .GroupBy(x => x.Ticker).ToDictionary(g => g.Key, g => g.First().PrecoAtual);
            var precosGerais = (await _context.AtivosGerais.AsNoTracking().Select(x => new { x.Ticker, x.PrecoAtual }).ToListAsync())
                .GroupBy(x => x.Ticker).ToDictionary(g => g.Key, g => g.First().PrecoAtual);

            foreach (var item in itens)
            {
                decimal custo = item.Quantidade * item.PrecoMedio;
                switch (item.TipoAtivo)
                {
                    case "RendaFixa":
                        vm.RendaFixa += custo;
                        break;
                    case "Fii":
                        vm.Fiis += precosFiis.TryGetValue(item.Ticker, out var pf) && pf > 0 ? item.Quantidade * pf : custo;
                        break;
                    case "Acao":
                        vm.Acoes += precosAcoes.TryGetValue(item.Ticker, out var pa) && pa > 0 ? item.Quantidade * pa : custo;
                        break;
                    case "Geral":
                        if (item.Ticker != null && item.Ticker.Contains("BTC")) vm.Acoes += item.PrecoMedio;
                        else vm.Acoes += precosGerais.TryGetValue(item.Ticker ?? string.Empty, out var pg) && pg > 0 ? item.Quantidade * pg : custo;
                        break;
                }
            }

            // ----- Caixa -----
            vm.Caixa = lancamentos.Where(x => x.Data.Date <= hoje).Sum(x => x.Tipo == "Entrada" ? x.Valor : x.Tipo == "Despesa" ? -x.Valor : 0m);

            // ----- Imóvel e veículo -----
            decimal fator = individual && financiamento?.Dono == "Casal" ? 0.5m : 1m;
            List<ParcelaProjecao> projecaoImovel = new();
            if (financiamento != null)
            {
                var resumo = _financiamento.Resumir(financiamento, hoje);
                projecaoImovel = resumo.Projecao;
                vm.Imovel = financiamento.ValorImovel * fator;
                vm.DividaImovel = resumo.SaldoAtual * fator;
            }

            foreach (var v in await _context.Veiculos.AsNoTracking().Where(v => v.Status == StatusVeiculo.Ativo).ToListAsync())
            {
                vm.Veiculo += v.ValorVeiculo;
                vm.DividaVeiculo += PlanejamentoFinanceiro.SaldoVeiculo(v, hoje);
            }

            // ----- Fluxo mensal (12 meses) -----
            var inicio12 = new DateTime(hoje.Year, hoje.Month, 1).AddMonths(-11);
            for (int i = 0; i < 12; i++)
            {
                var mes = inicio12.AddMonths(i);
                var doMes = lancamentos.Where(l => l.Data.Year == mes.Year && l.Data.Month == mes.Month).ToList();
                vm.Meses.Add(new ResumoMesViewModel
                {
                    Ano = mes.Year,
                    Mes = mes.Month,
                    Entradas = doMes.Where(l => l.Tipo == "Entrada").Sum(l => l.Valor),
                    Saidas = doMes.Where(l => l.Tipo == "Despesa").Sum(l => l.Valor)
                });
            }

            var mesAtual = vm.Meses.Last();
            vm.EntradasMes = mesAtual.Entradas;
            vm.SaidasMes = mesAtual.Saidas;

            decimal entradas12 = vm.Meses.Sum(m => m.Entradas);
            vm.TaxaPoupanca12m = entradas12 > 0 ? Math.Round((entradas12 - vm.Meses.Sum(m => m.Saidas)) / entradas12 * 100m, 1) : 0m;

            // ----- Evolução do patrimônio salvo -----
            var historico = await _context.EvolucaoPatrimonial.AsNoTracking()
                .Where(e => individual ? e.Dono == visao : e.Dono != "Casal")
                .Select(e => new EvolucaoPatrimonialDto { MesAno = e.MesAno, Patrimonio = e.PatrimonioLiquido })
                .ToListAsync();

            var serie = historico
                .GroupBy(e => e.MesAno)
                .Select(g => new EvolucaoPatrimonialDto { MesAno = g.Key, Patrimonio = g.Sum(x => x.Patrimonio) })
                .Where(e => e.Ano > 0)
                .OrderBy(e => e.Ano).ThenBy(e => e.Mes)
                .TakeLast(12)
                .ToList();

            vm.EvolucaoLabels = serie.Select(s => s.MesAno).ToList();
            vm.EvolucaoValores = serie.Select(s => s.Patrimonio).ToList();

            // ----- Reserva de emergência -----
            decimal parcela = (projecaoImovel.FirstOrDefault()?.ValorParcela ?? 0m) * fator;
            vm.CustoMensal = PlanejamentoFinanceiro.CustoMensalMedio(lancamentos, hoje) + parcela;

            // ----- Orçamento, cartões e vencimentos -----
            var tetos = await _context.OrcamentosCategoria.AsNoTracking().Where(o => o.Dono == visao).ToListAsync();
            var lancamentosHoje = lancamentos.Where(l => l.Data.Month == hoje.Month && l.Data.Year == hoje.Year).ToList();
            vm.Orcamentos = PlanejamentoFinanceiro.Orcamento(lancamentosHoje, tetos);
            vm.Variacoes = PlanejamentoFinanceiro.VariacaoCategorias(lancamentos, hoje.Year, hoje.Month);

            var cartoes = await _context.CartoesCredito.AsNoTracking().Where(c => c.Ativo).OrderBy(c => c.Nome).ToListAsync();
            vm.Cartoes = cartoes.Select(c => PlanejamentoFinanceiro.ResumirCartao(c, lancamentos, hoje)).ToList();

            var parcelas = PlanejamentoFinanceiro.VencimentosFinanciamento(projecaoImovel, fator, lancamentosHoje, hoje);
            vm.Vencimentos = PlanejamentoFinanceiro.Vencimentos(contas, lancamentosHoje, vm.Cartoes, parcelas, hoje);

            return vm;
        }
    }
}
