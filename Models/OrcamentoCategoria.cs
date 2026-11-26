using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Acoes_Fiis.Models
{
    [Table("OrcamentosCategoria")]
    public class OrcamentoCategoria
    {
        public int Id { get; set; }

        [Required, StringLength(50)]
        public string Categoria { get; set; } = string.Empty;

        [Column(TypeName = "decimal(18,2)")]
        public decimal ValorLimite { get; set; }

        [StringLength(20)]
        public string Dono { get; set; } = "Gabriel";
    }
}
