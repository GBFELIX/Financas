using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Acoes_Fiis.Models;

namespace Acoes_Fiis.DAOs.Interfaces
{
    /// <summary>
    /// DAO para tabelas de referencia de ativos e cotacoes (Recomendacao, RecomendacaoFii e AtivosGerais).
    /// </summary>
    public interface IAtivoReferenciaDao
    {
        Task<List<Recomendacao>> ListarAcoesAsync(bool somenteLeitura = true, CancellationToken ct = default);
        Task<List<RecomendacaoFii>> ListarFiisAsync(bool somenteLeitura = true, CancellationToken ct = default);
        Task<List<AtivoGeral>> ListarAtivosGeraisAsync(bool somenteLeitura = true, CancellationToken ct = default);

        Task<HashSet<string>> ListarTickersAcoesAsync(CancellationToken ct = default);
        Task<HashSet<string>> ListarTickersFiisAsync(CancellationToken ct = default);
        Task<Dictionary<string, string>> ListarClassesAtivosGeraisAsync(CancellationToken ct = default);

        void AdicionarAcao(Recomendacao acao);
        void AdicionarFii(RecomendacaoFii fii);
        void AdicionarAtivoGeral(AtivoGeral ativo);
        Task SalvarAlteracoesAsync(CancellationToken ct = default);
    }
}
