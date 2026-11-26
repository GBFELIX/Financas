using System.ComponentModel.DataAnnotations.Schema;

namespace Acoes_Fiis.Models
{
    [Table("Parametros")]
    public class Parametro
    {
        public int Id { get; set; }
        public decimal CdiAnual { get; set; }
        public DateTime DataAtualizacao { get; set; }

        /// <summary>Renda bruta anual que obriga a declarar o IR (padrão: exercício atual).</summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal LimiteIsencaoIr { get; set; } = 35584m;
    }
}
