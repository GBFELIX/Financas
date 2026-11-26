using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Acoes_Fiis.Models
{
    [Table("MetasFinanceiras")]
    public class MetaFinanceira
    {
        public int Id { get; set; }

        [Required, StringLength(80)]
        public string Nome { get; set; } = string.Empty;

        [Column(TypeName = "decimal(18,2)")]
        public decimal ValorAlvo { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal ValorGuardado { get; set; }

        public DateTime? DataAlvo { get; set; }

        [StringLength(20)]
        public string Dono { get; set; } = "Casal";

        public decimal Restante => Math.Max(0m, ValorAlvo - ValorGuardado);
        public decimal Percentual => ValorAlvo > 0 ? Math.Min(100m, Math.Round(ValorGuardado / ValorAlvo * 100m, 1)) : 0m;
        public bool Concluida => ValorAlvo > 0 && ValorGuardado >= ValorAlvo;

        /// <summary>Meses (inteiros, mínimo 1) entre <paramref name="hoje"/> e o prazo; null sem prazo ou prazo vencido.</summary>
        public int? MesesRestantes(DateTime hoje)
        {
            if (!DataAlvo.HasValue) return null;
            int meses = (DataAlvo.Value.Year - hoje.Year) * 12 + DataAlvo.Value.Month - hoje.Month;
            return meses < 0 ? null : Math.Max(1, meses);
        }

        /// <summary>Quanto guardar por mês para chegar no alvo a tempo; null sem prazo.</summary>
        public decimal? AporteMensal(DateTime hoje)
        {
            if (Concluida) return 0m;
            var meses = MesesRestantes(hoje);
            return meses.HasValue ? Math.Ceiling(Restante / meses.Value * 100m) / 100m : null;
        }
    }
}
