using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Acoes_Fiis.DAOs.Interfaces;
using Acoes_Fiis.Data;
using Acoes_Fiis.Models;
using Microsoft.EntityFrameworkCore;

namespace Acoes_Fiis.DAOs
{
    public class SaudeDao : ISaudeDao
    {
        private readonly Acoes_FiisContext _context;

        public SaudeDao(Acoes_FiisContext context)
        {
            _context = context;
        }

        public async Task<List<ConsultaMedica>> ListarConsultasPorVisaoAsync(string visao, CancellationToken ct = default)
        {
            var query = _context.ConsultasMedicas
                .AsNoTracking()
                .Include(c => c.Documentos)
                .AsQueryable();

            if (visao != "Casal")
            {
                query = query.Where(c => c.Dono == visao || c.Dono == "Casal");
            }

            return await query
                .OrderByDescending(c => c.DataHora)
                .ToListAsync(ct);
        }

        public async Task<ConsultaMedica?> ObterConsultaPorIdAsync(int id, bool incluirDocumentos = false, CancellationToken ct = default)
        {
            IQueryable<ConsultaMedica> query = _context.ConsultasMedicas;
            if (incluirDocumentos)
            {
                query = query.Include(c => c.Documentos);
            }

            return await query.FirstOrDefaultAsync(c => c.Id == id, ct);
        }

        public Task<bool> ConsultaExisteAsync(int id, CancellationToken ct = default)
        {
            return _context.ConsultasMedicas.AnyAsync(c => c.Id == id, ct);
        }

        public void AdicionarConsulta(ConsultaMedica consulta)
        {
            _context.ConsultasMedicas.Add(consulta);
        }

        public void RemoverConsulta(ConsultaMedica consulta)
        {
            _context.ConsultasMedicas.Remove(consulta);
        }

        public async Task<List<DocumentoSaude>> ListarDocumentosPorVisaoAsync(string visao, CancellationToken ct = default)
        {
            var query = _context.DocumentosSaude
                .AsNoTracking()
                .Include(d => d.ConsultaMedica)
                .AsQueryable();

            if (visao != "Casal")
            {
                query = query.Where(d => d.Dono == visao || d.Dono == "Casal");
            }

            return await query
                .OrderByDescending(d => d.DataDocumento)
                .ThenByDescending(d => d.Id)
                .ToListAsync(ct);
        }

        public async Task<DocumentoSaude?> ObterDocumentoPorIdAsync(int id, bool somenteLeitura = false, CancellationToken ct = default)
        {
            IQueryable<DocumentoSaude> query = somenteLeitura
                ? _context.DocumentosSaude.AsNoTracking()
                : _context.DocumentosSaude;

            return await query.FirstOrDefaultAsync(d => d.Id == id, ct);
        }

        public void AdicionarDocumento(DocumentoSaude documento)
        {
            _context.DocumentosSaude.Add(documento);
        }

        public void RemoverDocumento(DocumentoSaude documento)
        {
            _context.DocumentosSaude.Remove(documento);
        }

        public Task<int> ContarConsultasAgendadasPeriodoAsync(string visao, DateTime inicio, DateTime fim, CancellationToken ct = default)
        {
            return _context.ConsultasMedicas.CountAsync(c =>
                c.Status == "Agendada"
                && c.DataHora >= inicio
                && c.DataHora <= fim
                && (visao == "Casal" || c.Dono == visao || c.Dono == "Casal"), ct);
        }

        public Task SalvarAlteracoesAsync(CancellationToken ct = default)
        {
            return _context.SaveChangesAsync(ct);
        }
    }
}
