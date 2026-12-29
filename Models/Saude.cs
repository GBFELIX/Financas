using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Acoes_Fiis.Models
{
    [Table("ConsultasMedicas")]
    public class ConsultaMedica
    {
        [Key]
        public int Id { get; set; }

        [Required(ErrorMessage = "Informe a especialidade da consulta.")]
        [MaxLength(100)]
        public string Especialidade { get; set; } = string.Empty;

        [MaxLength(120)]
        public string? Medico { get; set; }

        [MaxLength(150)]
        public string? Local { get; set; }

        public DateTime DataHora { get; set; } = DateTime.Now;

        /// <summary>Agendada | Realizada | Cancelada</summary>
        [Required]
        [MaxLength(20)]
        public string Status { get; set; } = "Agendada";

        [MaxLength(250)]
        public string? Motivo { get; set; }

        [MaxLength(1000)]
        public string? Diagnostico { get; set; }

        [MaxLength(1000)]
        public string? Observacoes { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal? Valor { get; set; }

        [Required]
        [MaxLength(20)]
        public string Dono { get; set; } = "Gabriel";

        public DateTime DataCadastro { get; set; } = DateTime.Now;

        public virtual ICollection<DocumentoSaude> Documentos { get; set; } = new List<DocumentoSaude>();
    }

    [Table("DocumentosSaude")]
    public class DocumentoSaude
    {
        [Key]
        public int Id { get; set; }

        /// <summary>Prontuario | Receita | Exame | Atestado</summary>
        [Required]
        [MaxLength(30)]
        public string Tipo { get; set; } = "Prontuario";

        [Required(ErrorMessage = "Informe o título do documento.")]
        [MaxLength(150)]
        public string Titulo { get; set; } = string.Empty;

        public DateTime DataDocumento { get; set; } = DateTime.Today;

        [MaxLength(120)]
        public string? Medico { get; set; }

        [MaxLength(100)]
        public string? Especialidade { get; set; }

        [MaxLength(2000)]
        public string? Descricao { get; set; }

        [MaxLength(300)]
        public string? PathArquivo { get; set; }

        [MaxLength(200)]
        public string? NomeArquivoOriginal { get; set; }

        public int? ConsultaMedicaId { get; set; }

        [ForeignKey(nameof(ConsultaMedicaId))]
        public virtual ConsultaMedica? ConsultaMedica { get; set; }

        [Required]
        [MaxLength(20)]
        public string Dono { get; set; } = "Gabriel";

        public DateTime DataCadastro { get; set; } = DateTime.Now;
    }

    public class SaudeViewModel
    {
        public string VisaoAtual { get; set; } = "Gabriel";
        public List<ConsultaMedica> ConsultasFuturas { get; set; } = new();
        public List<ConsultaMedica> UltimasConsultas { get; set; } = new();
        public List<DocumentoSaude> Documentos { get; set; } = new();
        public List<ConsultaMedica> TodasConsultas { get; set; } = new();

        public ConsultaMedica? ProximaConsulta { get; set; }
        public int TotalProntuarios { get; set; }
        public int TotalReceitas { get; set; }
        public int TotalOutrosDocumentos { get; set; }
        public int ConsultasProximos15Dias { get; set; }
    }
}
