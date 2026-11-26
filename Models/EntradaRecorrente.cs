using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Acoes_Fiis.Models
{
    // Entrada que se repete todo mês (salário, aluguel recebido...). Base da projeção dos meses futuros.
    [Table("EntradasRecorrentes")]
    public class EntradaRecorrente
    {
        public int Id { get; set; }

        [Required, StringLength(80)]
        public string Descricao { get; set; } = string.Empty;

        [Column(TypeName = "decimal(18,2)")]
        public decimal Valor { get; set; }

        public int? DiaRecebimento { get; set; }

        [Required, StringLength(20)]
        public string Dono { get; set; } = "Gabriel";
    }
}
