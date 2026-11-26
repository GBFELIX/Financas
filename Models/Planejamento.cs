using System;
using System.Collections.Generic;

namespace Acoes_Fiis.Models
{
    public class OrcamentoItem
    {
        public string Categoria { get; set; } = string.Empty;
        public decimal Limite { get; set; }
        public decimal Gasto { get; set; }

        public decimal Restante => Limite - Gasto;
        public decimal Percentual => Limite > 0 ? Math.Round(Gasto / Limite * 100m, 1) : 0m;
        public string Cor => Percentual >= 100 ? "danger" : Percentual >= 80 ? "warning" : "success";
    }

    public class FaturaCartao
    {
        public string Situacao { get; set; } = string.Empty; // Fechada | Aberta | Próxima
        public DateTime Inicio { get; set; }
        public DateTime Fechamento { get; set; }
        public DateTime? Vencimento { get; set; }
        public decimal Total { get; set; }
        public int Itens { get; set; }
    }

    public class ResumoCartao
    {
        public CartaoCredito Cartao { get; set; } = new();
        public FaturaCartao Anterior { get; set; } = new();
        public FaturaCartao Atual { get; set; } = new();
        public FaturaCartao Proxima { get; set; } = new();

        /// <summary>Tudo que ainda vai virar fatura a pagar: fatura fechada em aberto + aberta + futuras.</summary>
        public decimal Comprometido { get; set; }

        public decimal? LimiteDisponivel => Cartao.Limite.HasValue ? Cartao.Limite.Value - Comprometido : null;
        public decimal PercentualLimite => Cartao.Limite.HasValue && Cartao.Limite.Value > 0 ? Math.Round(Comprometido / Cartao.Limite.Value * 100m, 1) : 0m;
    }

    /// <summary>Compra parcelada em andamento (parcelas ligadas por GrupoParcelas).</summary>
    public class ParcelamentoAtivo
    {
        public Guid Grupo { get; set; }
        public string Descricao { get; set; } = string.Empty;
        public string? Pagamento { get; set; }
        public string? Categoria { get; set; }
        public string Dono { get; set; } = string.Empty;
        public int Total { get; set; }
        public int Pagas { get; set; }
        public int Restantes { get; set; }
        public decimal ValorParcela { get; set; }
        public decimal ValorRestante { get; set; }
        public DateTime? ProximaData { get; set; }
        public DateTime UltimaData { get; set; }
    }

    public class ComprometidoMes
    {
        public int Ano { get; set; }
        public int Mes { get; set; }
        public decimal Valor { get; set; }
    }

    /// <summary>Gasto de uma categoria no mês frente à média dos meses anteriores.</summary>
    public class VariacaoCategoria
    {
        public string Categoria { get; set; } = string.Empty;
        public decimal Atual { get; set; }
        public decimal Media { get; set; }

        public decimal Diferenca => Atual - Media;
        public decimal Percentual => Media > 0 ? Math.Round((Atual / Media - 1m) * 100m, 0) : 0m;

        /// <summary>Acima da média de forma relevante: +20% e pelo menos R$ 50.</summary>
        public bool Acima => Media > 0 && Atual > Media * 1.2m && Diferenca >= 50m;
    }

    public class FechamentoMes
    {
        public int Ano { get; set; }
        public int Mes { get; set; }
        public decimal Entradas { get; set; }
        public decimal Gastos { get; set; }       // despesas sem aporte em investimento
        public decimal Investido { get; set; }
        public decimal Sobra => Entradas - Gastos - Investido;
        public decimal Guardado => Entradas - Gastos;   // sobra + investido
        public decimal TaxaPoupanca => Entradas > 0 ? Math.Round(Guardado / Entradas * 100m, 1) : 0m;
        public decimal? GuardadoMesAnterior { get; set; }
        public List<KeyValuePair<string, decimal>> TopCategorias { get; set; } = new();
        public List<OrcamentoItem> Orcamentos { get; set; } = new();
        public List<VariacaoCategoria> Variacoes { get; set; } = new();
        public List<Financeiro> MaioresGastos { get; set; } = new();
        public int Lancamentos { get; set; }
    }

    public class VencimentoItem
    {
        public string Descricao { get; set; } = string.Empty;
        public decimal Valor { get; set; }
        public DateTime Data { get; set; }
        public string Tipo { get; set; } = string.Empty; // Conta | Fatura | Financiamento

        public int Dias => (Data.Date - DateTime.Today).Days;
        public bool Atrasado => Dias < 0;
    }
}
