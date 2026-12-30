using System;
using System.ComponentModel.DataAnnotations.Schema;

namespace Acoes_Fiis.Models
{
    [Table("Carteira")]
    public class Carteira
    {
        public int Id { get; set; }
        public string Ticker { get; set; } = string.Empty;
        public int Quantidade { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal PrecoMedio { get; set; }

        public string? TipoAtivo { get; set; }
        public string? Setor { get; set; }

        public bool Favorito { get; set; } = false;
        public DateTime DataCompra { get; set; } = DateTime.Now;

        [Column(TypeName = "decimal(18,2)")]
        public decimal? TaxaRentabilidade { get; set; }

        public string Dono { get; set; } = "Gabriel";
    }

    public class FolhaPagamento
    {
        public int Id { get; set; }
        public int Ano { get; set; }
        public int Mes { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal SalarioBruto { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal Descontos { get; set; }

        public string? PathPdf { get; set; }
        public string Visao { get; set; } = "Gabriel";
        public DateTime DataRegistro { get; set; } = DateTime.Now;
    }
}