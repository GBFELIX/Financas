using Acoes_Fiis.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Acoes_Fiis.Services
{
    public class FinanciamentoService
    {
        // Premissas do contrato (ajuste aqui se mudarem)
        private const decimal TaxaTrAnual = 2.07m;          // % a.a., corrige saldo e prestação todo mês
        private const decimal TaxasBancariasFixas = 54.00m; // seguro + tarifa somados a cada parcela

        public List<ParcelaProjecao> GerarSimulacao(Price f, bool incluirExtras = true)
        {
            var projecao = new List<ParcelaProjecao>();

            decimal saldo = f.SaldoDevedorInicial;
            if (saldo <= 0 || f.PrazoMeses <= 0) return projecao;

            decimal taxaMensal = f.TaxaJurosAnual / 12 / 100;
            decimal taxaTrMensal = TaxaTrAnual / 12 / 100;

            // Com taxa zero a fórmula da Price divide por zero: a prestação vira só o saldo dividido pelo prazo
            decimal prestacaoPuraPrice;
            if (taxaMensal == 0)
            {
                prestacaoPuraPrice = Math.Round(saldo / f.PrazoMeses, 2);
            }
            else
            {
                double fator = Math.Pow(1 + (double)taxaMensal, f.PrazoMeses);
                prestacaoPuraPrice = Math.Round(saldo * taxaMensal * (decimal)fator / ((decimal)fator - 1), 2);
            }

            // Vários aportes no mesmo mês são somados (antes só o primeiro era considerado)
            var aportesPorMes = incluirExtras
                ? (f.AportesPontuais ?? new List<AporteExtra>())
                    .GroupBy(a => a.MesReferencia)
                    .ToDictionary(g => g.Key, g => g.Sum(a => a.Valor))
                : new Dictionary<int, decimal>();

            decimal extraMensal = incluirExtras ? f.AporteExtraMensal ?? 0 : 0;

            for (int i = 1; i <= f.PrazoMeses && saldo > 0.01m; i++)
            {
                decimal saldoCorrigido = Math.Round(saldo * (1 + taxaTrMensal), 2);
                prestacaoPuraPrice = Math.Round(prestacaoPuraPrice * (1 + taxaTrMensal), 2);

                decimal jurosNoMes = Math.Round(saldoCorrigido * taxaMensal, 2);
                decimal amortizacaoNoMes = prestacaoPuraPrice - jurosNoMes;

                decimal extraDoMes = extraMensal + (aportesPorMes.TryGetValue(i, out var pontual) ? pontual : 0);
                decimal totalAmortizado = Math.Min(amortizacaoNoMes + extraDoMes, saldoCorrigido);

                saldo = saldoCorrigido - totalAmortizado;

                projecao.Add(new ParcelaProjecao
                {
                    Numero = i,
                    Data = f.DataInicio.AddMonths(i - 1),
                    ValorParcela = Math.Round(totalAmortizado + jurosNoMes + TaxasBancariasFixas, 2),
                    Amortizacao = Math.Round(totalAmortizado, 2),
                    Juros = jurosNoMes,
                    SaldoDevedorRestante = Math.Max(0, Math.Round(saldo, 2))
                });
            }
            return projecao;
        }

        /// <summary>Resumo do cenário: situação hoje, totais e economia obtida com os aportes extras.</summary>
        public ResumoFinanciamento Resumir(Price f, DateTime? hoje = null)
        {
            var agora = hoje ?? DateTime.Today;
            var projecao = GerarSimulacao(f);
            var semExtras = GerarSimulacao(f, incluirExtras: false);

            // Parcelas com vencimento até o mês atual (inclusive) já contam como pagas
            var vencidas = projecao.Where(p => (p.Data.Year, p.Data.Month).CompareTo((agora.Year, agora.Month)) <= 0).ToList();

            return new ResumoFinanciamento
            {
                Projecao = projecao,
                ParcelasPagas = vencidas.Count,
                SaldoAtual = vencidas.Count == 0 ? f.SaldoDevedorInicial : vencidas.Last().SaldoDevedorRestante,
                ProximaParcela = projecao.Skip(vencidas.Count).FirstOrDefault(),
                PrimeiraParcela = projecao.FirstOrDefault(),
                TotalJuros = projecao.Sum(p => p.Juros),
                TotalPago = projecao.Sum(p => p.ValorParcela),
                Quitacao = projecao.LastOrDefault()?.Data,
                JurosSemExtras = semExtras.Sum(p => p.Juros),
                MesesSemExtras = semExtras.Count
            };
        }
    }

    public class ResumoFinanciamento
    {
        public List<ParcelaProjecao> Projecao { get; set; } = new();
        public int ParcelasPagas { get; set; }
        public decimal SaldoAtual { get; set; }
        public ParcelaProjecao? ProximaParcela { get; set; }
        public ParcelaProjecao? PrimeiraParcela { get; set; }
        public decimal TotalJuros { get; set; }
        public decimal TotalPago { get; set; }
        public DateTime? Quitacao { get; set; }
        public decimal JurosSemExtras { get; set; }
        public int MesesSemExtras { get; set; }

        public int ParcelasRestantes => Projecao.Count - ParcelasPagas;
        public decimal EconomiaJuros => Math.Max(0, JurosSemExtras - TotalJuros);
        public int MesesEconomizados => Math.Max(0, MesesSemExtras - Projecao.Count);
        public int ProgressoPct => Projecao.Count > 0 ? ParcelasPagas * 100 / Projecao.Count : 0;
    }
}
