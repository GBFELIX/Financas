using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Acoes_Fiis.Models
{
    [Table("Veiculos")]
    public class Veiculo
    {
        [Key]
        public int Id { get; set; }

        // ==========================================
        // DADOS DO VEÍCULO (Central de Controle)
        // ==========================================
        [Required(ErrorMessage = "Informe o modelo do veículo.")]
        [MaxLength(100)]
        [Display(Name = "Modelo do Veículo (Ex: HB20 1.0)")]
        public string Modelo { get; set; }

        [Display(Name = "Status")]
        public StatusVeiculo Status { get; set; } = StatusVeiculo.Simulacao;

        [MaxLength(8)]
        [Display(Name = "Placa")]
        public string? Placa { get; set; }

        [Display(Name = "Quilometragem Atual")]
        public int? QuilometragemAtual { get; set; }

        public DateTime DataCriacao { get; set; } = DateTime.Now;

        [Display(Name = "Data da Compra")]
        public DateTime? DataCompra { get; set; }


        // ==========================================
        // DADOS DO FINANCIAMENTO (Salvos no Banco)
        // ==========================================
        [Required(ErrorMessage = "O valor do veículo é obrigatório.")]
        [Display(Name = "Valor do Veículo (R$)")]
        [Range(1000, 10000000, ErrorMessage = "Insira um valor válido para o veículo.")]
        [Column(TypeName = "decimal(18,2)")]
        public decimal ValorVeiculo { get; set; }

        [Display(Name = "Valor da Entrada (R$)")]
        [Column(TypeName = "decimal(18,2)")]
        public decimal ValorEntrada { get; set; }

        [Required(ErrorMessage = "A taxa de juros é obrigatória.")]
        [Display(Name = "Taxa de Juros (% ao Mês)")]
        [Range(0.01, 20, ErrorMessage = "A taxa de juros deve ser maior que zero.")]
        [Column(TypeName = "decimal(18,2)")]
        public decimal TaxaJurosMensal { get; set; }

        [Required(ErrorMessage = "O prazo é obrigatório.")]
        [Display(Name = "Prazo (Meses)")]
        [Range(1, 120, ErrorMessage = "O prazo deve ser entre 1 e 120 meses.")]
        public int PrazoMeses { get; set; }

        [Display(Name = "Sistema de Amortização")]
        public SistemaAmortizacao TipoSistema { get; set; } = SistemaAmortizacao.Price;


        // ==========================================
        // RELACIONAMENTOS (Agenda do Carro)
        // ==========================================
        public virtual ICollection<Manutencao> Manutencoes { get; set; } = new List<Manutencao>();


        // ==========================================
        // CÁLCULOS TEMPORÁRIOS DA TELA (Não vão pro Banco)
        // ==========================================
        [NotMapped]
        public decimal ValorFinanciado => Math.Max(0, ValorVeiculo - ValorEntrada);

        [NotMapped]
        [Display(Name = "Total de Juros a Pagar")]
        public decimal TotalJurosPago { get; set; }

        [NotMapped]
        [Display(Name = "Valor Total Final")]
        public decimal ValorTotalPago { get; set; }

        [NotMapped]
        public List<ParcelaFinanciamento> Parcelas { get; set; } = new List<ParcelaFinanciamento>();

        [NotMapped]
        public bool SimulacaoRealizada => Parcelas != null && Parcelas.Count > 0;
    }


    // ==========================================
    // CLASSES AUXILIARES E TABELAS RELACIONADAS
    // ==========================================

    [Table("Manutencoes")]
    public class Manutencao
    {
        [Key]
        public int Id { get; set; }

        public int VeiculoId { get; set; }

        [ForeignKey("VeiculoId")]
        public virtual Veiculo Veiculo { get; set; }

        [Required(ErrorMessage = "Informe o serviço a ser realizado.")]
        [MaxLength(150)]
        [Display(Name = "Serviço (Ex: Troca de Óleo)")]
        public string Servico { get; set; }

        [Display(Name = "Data Agendada")]
        public DateTime DataAgendada { get; set; }

        [Display(Name = "Km de Referência")]
        public int? KmReferencia { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Custo Estimado (R$)")]
        public decimal? CustoEstimado { get; set; }

        public bool Realizada { get; set; } = false;
    }

    // Estrutura de cada linha da tabela de amortização (Usada apenas na View)
    public class ParcelaFinanciamento
    {
        public int Mes { get; set; }
        public decimal Prestacao { get; set; }
        public decimal Amortizacao { get; set; }
        public decimal Juros { get; set; }
        public decimal SaldoDevedor { get; set; }
    }

    public enum SistemaAmortizacao
    {
        [Display(Name = "Tabela Price (Parcelas Fixas)")]
        Price = 0,

        [Display(Name = "SAC (Parcelas Decrescentes)")]
        SAC = 1
    }

    public enum StatusVeiculo
    {
        [Display(Name = "Apenas Simulação")]
        Simulacao = 0,

        [Display(Name = "Financiamento Ativo / Na Garagem")]
        Ativo = 1,

        [Display(Name = "Quitado / Vendido")]
        Quitado = 2
    }
}