using System;
using System.Linq;
using Acoes_Fiis.Data;
using Microsoft.Extensions.Caching.Memory;

namespace Acoes_Fiis.Services
{
    public readonly record struct AlertasMenuDto(int Veiculo, int Saude);

    /// <summary>
    /// Fornece contadores de alertas do menu superior (Veículo e Saúde) com cache em memória
    /// para evitar queries síncronas repetidas no banco a cada navegação de página.
    /// </summary>
    public class AlertaMenuService
    {
        private static readonly TimeSpan DuracaoCache = TimeSpan.FromMinutes(3);
        private static readonly string[] Visoes = { "Gabriel", "Ela", "Casal" };

        private readonly Acoes_FiisContext _context;
        private readonly IMemoryCache _cache;

        public AlertaMenuService(Acoes_FiisContext context, IMemoryCache cache)
        {
            _context = context;
            _cache = cache;
        }

        public AlertasMenuDto ObterAlertas(string? visao)
        {
            string visaoNorm = string.IsNullOrWhiteSpace(visao) ? "Gabriel" : visao;
            string chave = $"alertas_menu_{visaoNorm}";

            if (_cache.TryGetValue(chave, out AlertasMenuDto cached))
            {
                return cached;
            }

            int veiculo = 0;
            int saude = 0;

            try
            {
                var limiteVeiculo = DateTime.Now.AddDays(30);
                veiculo = _context.Manutencoes.Count(m => !m.Realizada && m.DataAgendada <= limiteVeiculo);
            }
            catch
            {
                // Ignora se o banco estiver indisponível durante inicialização
            }

            try
            {
                var hojeInicio = DateTime.Today;
                var limiteSaude = DateTime.Now.AddDays(15);
                saude = _context.ConsultasMedicas.Count(c =>
                    c.Status == "Agendada"
                    && c.DataHora >= hojeInicio
                    && c.DataHora <= limiteSaude
                    && (visaoNorm == "Casal" || c.Dono == visaoNorm || c.Dono == "Casal"));
            }
            catch
            {
                // Ignora se a tabela ConsultasMedicas ainda não foi criada no banco
            }

            var resultado = new AlertasMenuDto(veiculo, saude);
            _cache.Set(chave, resultado, DuracaoCache);
            return resultado;
        }

        public void Invalidar()
        {
            foreach (var v in Visoes)
            {
                _cache.Remove($"alertas_menu_{v}");
            }
        }
    }
}
