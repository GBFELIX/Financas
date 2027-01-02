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
    public class FinanceiroDao : IFinanceiroDao
    {
        private readonly Acoes_FiisContext _context;

        public FinanceiroDao(Acoes_FiisContext context)
        {
            _context = context;
        }

        public Task<List<Financeiro>> ListarPorPeriodoEVisaoAsync(
            string visao,
            DateTime inicio,
            DateTime fim,
            bool somenteLeitura = true,
            CancellationToken ct = default)
        {
            IQueryable<Financeiro> query = somenteLeitura
                ? _context.Financeiro.AsNoTracking()
                : _context.Financeiro;

            if (visao != "Casal")
            {
                query = query.Where(x => x.Dono == visao || x.Dono == "Casal");
            }

            var dataFimInclusiva = fim.Date.AddDays(1);
            query = query.Where(x => x.Data >= inicio.Date && x.Data < dataFimInclusiva);

            return query.OrderByDescending(x => x.Data).ToListAsync(ct);
        }

        public async Task<Dictionary<string, Financeiro>> ListarPorPluggyIdsAsync(
            IEnumerable<string> pluggyIds,
            bool somenteLeitura = false,
            CancellationToken ct = default)
        {
            var idSet = new HashSet<string>(
                pluggyIds.Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim()),
                StringComparer.OrdinalIgnoreCase);

            if (idSet.Count == 0)
            {
                return new Dictionary<string, Financeiro>(StringComparer.OrdinalIgnoreCase);
            }

            IQueryable<Financeiro> query = somenteLeitura
                ? _context.Financeiro.AsNoTracking()
                : _context.Financeiro;

            // Evita ids.Contains(...) que gera OPENJSON no EF Core 8 (incompatível com SQL Server compat < 130 em lotes grandes)
            var encontrados = await query
                .Where(x => x.PluggyTransactionId != null)
                .ToListAsync(ct);

            return encontrados
                .Where(x => !string.IsNullOrWhiteSpace(x.PluggyTransactionId) && idSet.Contains(x.PluggyTransactionId!))
                .GroupBy(x => x.PluggyTransactionId!, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        }

        public Task<List<CartaoCredito>> ListarCartoesAtivosAsync(CancellationToken ct = default)
        {
            return _context.CartoesCredito
                .AsNoTracking()
                .Where(c => c.Ativo)
                .OrderBy(c => c.Nome)
                .ToListAsync(ct);
        }

        public void AdicionarVarios(IEnumerable<Financeiro> lancamentos)
        {
            _context.Financeiro.AddRange(lancamentos);
        }

        public Task SalvarAlteracoesAsync(CancellationToken ct = default)
        {
            return _context.SaveChangesAsync(ct);
        }
    }
}
