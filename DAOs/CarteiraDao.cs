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
    public class CarteiraDao : ICarteiraDao
    {
        private readonly Acoes_FiisContext _context;

        public CarteiraDao(Acoes_FiisContext context)
        {
            _context = context;
        }

        public Task<List<Carteira>> ListarPorVisaoAsync(string visao, bool somenteLeitura = true, CancellationToken ct = default)
        {
            IQueryable<Carteira> query = somenteLeitura
                ? _context.Carteira.AsNoTracking()
                : _context.Carteira;

            if (visao != "Casal")
            {
                query = query.Where(x => x.Dono == visao || x.Dono == "Casal");
            }

            return query.ToListAsync(ct);
        }

        public Task<List<Carteira>> ListarTodosAsync(bool somenteLeitura = false, CancellationToken ct = default)
        {
            IQueryable<Carteira> query = somenteLeitura
                ? _context.Carteira.AsNoTracking()
                : _context.Carteira;

            return query.ToListAsync(ct);
        }

        public Task<Carteira?> ObterPorIdAsync(int id, bool somenteLeitura = false, CancellationToken ct = default)
        {
            IQueryable<Carteira> query = somenteLeitura
                ? _context.Carteira.AsNoTracking()
                : _context.Carteira;

            return query.FirstOrDefaultAsync(x => x.Id == id, ct);
        }

        public Task<Carteira?> ObterPorTickerEDonoAsync(string ticker, string dono, CancellationToken ct = default)
        {
            return _context.Carteira.FirstOrDefaultAsync(x => x.Ticker == ticker && x.Dono == dono, ct);
        }

        public void Adicionar(Carteira item)
        {
            _context.Carteira.Add(item);
        }

        public void Remover(Carteira item)
        {
            _context.Carteira.Remove(item);
        }

        public void RemoverVarios(IEnumerable<Carteira> itens)
        {
            _context.Carteira.RemoveRange(itens);
        }

        public Task<Parametro?> ObterParametroAtualAsync(bool somenteLeitura = true, CancellationToken ct = default)
        {
            IQueryable<Parametro> query = somenteLeitura
                ? _context.Parametro.AsNoTracking()
                : _context.Parametro;

            return query.FirstOrDefaultAsync(ct);
        }

        public Task<List<MetaAlocacao>> ListarMetasAlocacaoAsync(bool somenteLeitura = true, CancellationToken ct = default)
        {
            IQueryable<MetaAlocacao> query = somenteLeitura
                ? _context.MetasAlocacao.AsNoTracking()
                : _context.MetasAlocacao;

            return query.ToListAsync(ct);
        }

        public Task SalvarAlteracoesAsync(CancellationToken ct = default)
        {
            return _context.SaveChangesAsync(ct);
        }
    }
}
