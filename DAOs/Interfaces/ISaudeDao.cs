using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Acoes_Fiis.Models;

namespace Acoes_Fiis.DAOs.Interfaces
{
    public interface ISaudeDao
    {
        Task<List<ConsultaMedica>> ListarConsultasPorVisaoAsync(string visao, CancellationToken ct = default);
        Task<ConsultaMedica?> ObterConsultaPorIdAsync(int id, bool incluirDocumentos = false, CancellationToken ct = default);
        Task<bool> ConsultaExisteAsync(int id, CancellationToken ct = default);
        void AdicionarConsulta(ConsultaMedica consulta);
        void RemoverConsulta(ConsultaMedica consulta);

        Task<List<DocumentoSaude>> ListarDocumentosPorVisaoAsync(string visao, CancellationToken ct = default);
        Task<DocumentoSaude?> ObterDocumentoPorIdAsync(int id, bool somenteLeitura = false, CancellationToken ct = default);
        void AdicionarDocumento(DocumentoSaude documento);
        void RemoverDocumento(DocumentoSaude documento);

        Task<int> ContarConsultasAgendadasPeriodoAsync(string visao, DateTime inicio, DateTime fim, CancellationToken ct = default);
        Task SalvarAlteracoesAsync(CancellationToken ct = default);
    }
}
