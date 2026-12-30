using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Acoes_Fiis.Models;

namespace Acoes_Fiis.DAOs.Interfaces
{
    public interface ICarteiraDao
    {
        Task<List<Carteira>> ListarPorVisaoAsync(string visao, bool somenteLeitura = true, CancellationToken ct = default);
        Task<List<Carteira>> ListarTodosAsync(bool somenteLeitura = false, CancellationToken ct = default);
        Task<Carteira?> ObterPorIdAsync(int id, bool somenteLeitura = false, CancellationToken ct = default);
        Task<Carteira?> ObterPorTickerEDonoAsync(string ticker, string dono, CancellationToken ct = default);
        void Adicionar(Carteira item);
        void Remover(Carteira item);
        void RemoverVarios(IEnumerable<Carteira> itens);

        Task<Parametro?> ObterParametroAtualAsync(bool somenteLeitura = true, CancellationToken ct = default);
        Task<List<MetaAlocacao>> ListarMetasAlocacaoAsync(bool somenteLeitura = true, CancellationToken ct = default);
        Task SalvarAlteracoesAsync(CancellationToken ct = default);
    }
}
