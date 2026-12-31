using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using Acoes_Fiis.DTOs.Carteira;

namespace Acoes_Fiis.Models
{
    [Table("ControleFinanceiro")]
    public class Financeiro
    {
        public int Id { get; set; }

        public string Descricao { get; set; } = string.Empty;

        [Column(TypeName = "decimal(18,2)")]
        public decimal Valor { get; set; }
        public DateTime Data { get; set; } = DateTime.Now;

        public string Tipo { get; set; } = string.Empty;

        public string? Categoria { get; set; }

        public string? Pagamento { get; set; }

        public string Dono { get; set; } = "Gabriel";
        public DateTime? DataRegistro { get; set; } = DateTime.Now;

        /// <summary>Liga as parcelas de uma mesma compra parcelada.</summary>
        public Guid? GrupoParcelas { get; set; }

        /// <summary>Conta fixa quitada por este lançamento (vínculo por id, não por nome).</summary>
        public int? ContaFixaId { get; set; }

        [System.ComponentModel.DataAnnotations.StringLength(500)]
        public string? Nota { get; set; }

        /// <summary>Nome do arquivo do comprovante dentro de App_Data/anexos.</summary>
        [System.ComponentModel.DataAnnotations.StringLength(200)]
        public string? Anexo { get; set; }

        /// <summary>Identificador único da transação no Meu Pluggy (evita duplicatas e permite atualizar divergências).</summary>
        [System.ComponentModel.DataAnnotations.StringLength(100)]
        public string? PluggyTransactionId { get; set; }
    }

    public class FluxoCaixaViewModel
    {
        public List<Financeiro> Lancamentos { get; set; } = new List<Financeiro>();

        public int MesAtual { get; set; }

        public int AnoAtual { get; set; }

        public decimal TotalEntradas => Lancamentos.Where(x => x.Tipo == "Entrada").Sum(x => x.Valor);

        public decimal TotalDespesas => Lancamentos.Where(x => x.Tipo == "Despesa").Sum(x => x.Valor);

        public decimal InvestimentoMesCorrente => Lancamentos.Where(x => x.Categoria == "Investimento").Sum(x => x.Valor);

        public decimal RendimentoRendaFixaMes { get; set; }

        public decimal SobraEstimada => (TotalEntradas - TotalDespesas) + RendimentoRendaFixaMes;

        public decimal TotalAnual { get; set; }

        public decimal TotalPagoCasa { get; set; }

        public decimal TotalPendenteCasa { get; set; }

        public decimal ValorParcelaAtual { get; set; }

        public decimal TotalAmortizacaoMes { get; set; }

        public bool ParcelaPaga { get; set; }

        public List<ContaFixa> ContasFixas { get; set; } = new List<ContaFixa>();
        public List<EntradaRecorrente> EntradasRecorrentes { get; set; } = new List<EntradaRecorrente>();

        public decimal MediaSobraHistorica { get; set; }

        public List<ResumoMesViewModel> ResumoMensal { get; set; } = new List<ResumoMesViewModel>();

        public decimal EntradasMesCorrente { get; set; }

        public decimal SaidasMesCorrente { get; set; }

        public decimal PatrimonioTotalReal { get; set; }

        public decimal TotalRendaVariavel { get; set; }

        /// <summary>Saldo real em conta hoje: entradas menos saídas com data até hoje.</summary>
        public decimal SaldoEmConta { get; set; }

        public List<OrcamentoItem> Orcamentos { get; set; } = new List<OrcamentoItem>();
        public List<OrcamentoCategoria> Tetos { get; set; } = new List<OrcamentoCategoria>();
        public List<ResumoCartao> Cartoes { get; set; } = new List<ResumoCartao>();
        public List<VencimentoItem> Vencimentos { get; set; } = new List<VencimentoItem>();
        public List<ParcelamentoAtivo> Parcelamentos { get; set; } = new List<ParcelamentoAtivo>();
        public List<ComprometidoMes> ComprometidoMeses { get; set; } = new List<ComprometidoMes>();
        public List<VariacaoCategoria> Variacoes { get; set; } = new List<VariacaoCategoria>();
        public int Ano { get; set; }
        public int Mes { get; set; }
        public decimal Entradas { get; set; }
        public decimal Saidas { get; set; }
    }

}