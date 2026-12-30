using System;
using System.Collections.Generic;
using Acoes_Fiis.Models;
using Microsoft.AspNetCore.Http;

namespace Acoes_Fiis.DTOs.Saude
{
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

    public class SalvarConsultaDto
    {
        public int? Id { get; set; }
        public string Especialidade { get; set; } = string.Empty;
        public string? Medico { get; set; }
        public string? Local { get; set; }
        public DateTime DataHora { get; set; }
        public string Status { get; set; } = "Agendada";
        public string? Motivo { get; set; }
        public string? Diagnostico { get; set; }
        public string? Observacoes { get; set; }
        public string? Valor { get; set; }
        public string? Dono { get; set; }
        public string? Visao { get; set; }
    }

    public class ConcluirConsultaDto
    {
        public int Id { get; set; }
        public string? Diagnostico { get; set; }
        public string? Observacoes { get; set; }
        public string? Valor { get; set; }
        public string? Visao { get; set; }
    }

    public class SalvarDocumentoSaudeDto
    {
        public int? Id { get; set; }
        public string Tipo { get; set; } = "Prontuario";
        public string Titulo { get; set; } = string.Empty;
        public DateTime DataDocumento { get; set; }
        public string? Medico { get; set; }
        public string? Especialidade { get; set; }
        public string? Descricao { get; set; }
        public int? ConsultaMedicaId { get; set; }
        public string? Dono { get; set; }
        public IFormFile? Arquivo { get; set; }
        public string? Visao { get; set; }
    }

    public class ResultadoSaudeDto
    {
        public bool Sucesso { get; set; }
        public string Mensagem { get; set; } = string.Empty;
        public string AbaDestino { get; set; } = "futuras";
    }

    public class ArquivoDocumentoDto
    {
        public string CaminhoFisico { get; set; } = string.Empty;
        public string ContentType { get; set; } = "application/octet-stream";
        public string NomeDownload { get; set; } = string.Empty;
    }
}
