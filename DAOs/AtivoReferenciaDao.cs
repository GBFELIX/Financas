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
    public class AtivoReferenciaDao : IAtivoReferenciaDao
    {
        private readonly Acoes_FiisContext _context;

        public AtivoReferenciaDao(Acoes_FiisContext context)
        {
            _context = context;
        }

        public Task<List<Recomendacao>> ListarAcoesAsync(bool somenteLeitura = true, CancellationToken ct = default)
        {
            IQueryable<Recomendacao> query = somenteLeitura
                ? _context.Recomendacao.AsNoTracking()
                : _context.Recomendacao;

            return query.ToListAsync(ct);
        }

        public Task<List<RecomendacaoFii>> ListarFiisAsync(bool somenteLeitura = true, CancellationToken ct = default)
        {
            IQueryable<RecomendacaoFii> query = somenteLeitura
                ? _context.RecomendacaoFii.AsNoTracking()
                : _context.RecomendacaoFii;

            return query.ToListAsync(ct);
        }

        public Task<List<AtivoGeral>> ListarAtivosGeraisAsync(bool somenteLeitura = true, CancellationToken ct = default)
        {
            IQueryable<AtivoGeral> query = somenteLeitura
                ? _context.AtivosGerais.AsNoTracking()
                : _context.AtivosGerais;

            return query.ToListAsync(ct);
        }

        public async Task<HashSet<string>> ListarTickersAcoesAsync(CancellationToken ct = default)
        {
            var tickers = await _context.Recomendacao.AsNoTracking()
                .Select(x => x.Ticker)
                .ToListAsync(ct);

            return tickers.ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        public async Task<HashSet<string>> ListarTickersFiisAsync(CancellationToken ct = default)
        {
            var tickers = await _context.RecomendacaoFii.AsNoTracking()
                .Select(x => x.Ticker)
                .ToListAsync(ct);

            return tickers.ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        public async Task<Dictionary<string, string>> ListarClassesAtivosGeraisAsync(CancellationToken ct = default)
        {
            var gerais = await _context.AtivosGerais.AsNoTracking()
                .Select(x => new { x.Ticker, x.ClasseAtivo })
                .ToListAsync(ct);

            return gerais
                .GroupBy(x => x.Ticker, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().ClasseAtivo, StringComparer.OrdinalIgnoreCase);
        }

        public void AdicionarAcao(Recomendacao acao)
        {
            _context.Recomendacao.Add(acao);
        }

        public void AdicionarFii(RecomendacaoFii fii)
        {
            _context.RecomendacaoFii.Add(fii);
        }

        public void AdicionarAtivoGeral(AtivoGeral ativo)
        {
            _context.AtivosGerais.Add(ativo);
        }

        public Task SalvarAlteracoesAsync(CancellationToken ct = default)
        {
            return _context.SaveChangesAsync(ct);
        }
    }
}
