using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Acoes_Fiis.Models
{
    [Table("CartaoCredito")]
    public class CartaoCredito
    {
        public int Id { get; set; }

        [Required, StringLength(50)]
        public string Nome { get; set; } = string.Empty;

        public bool Ativo { get; set; } = true;

        public int? DiaFechamento { get; set; }

        public int? DiaVencimento { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal? Limite { get; set; }
    }
}
