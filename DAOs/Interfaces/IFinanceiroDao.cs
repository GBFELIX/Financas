using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Acoes_Fiis.Models;

namespace Acoes_Fiis.DAOs.Interfaces
{
    public interface IFinanceiroDao
    {
        Task<List<Financeiro>> ListarPorPeriodoEVisaoAsync(string visao, DateTime inicio, DateTime fim, bool somenteLeitura = true, CancellationToken ct = default);
        Task<Dictionary<string, Financeiro>> ListarPorPluggyIdsAsync(IEnumerable<string> pluggyIds, bool somenteLeitura = false, CancellationToken ct = default);
        Task<List<CartaoCredito>> ListarCartoesAtivosAsync(CancellationToken ct = default);
        void AdicionarVarios(IEnumerable<Financeiro> lancamentos);
        Task SalvarAlteracoesAsync(CancellationToken ct = default);
    }
}
