using System;
using System.Threading;
using System.Threading.Tasks;
using Acoes_Fiis.Data;
using Acoes_Fiis.DTOs.Pluggy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Acoes_Fiis.Services
{
    /// <summary>
    /// Rotina automática em segundo plano para o Meu Pluggy:
    /// - Atualiza a carteira de investimentos automaticamente a cada 1 dia (configurável em pluggy.json).
    /// - Sincroniza despesas confirmadas (conta bancária + cartão de crédito) no Financeiro a cada 6 horas,
    ///   inserindo novas e atualizando alteradas no banco a partir da data de início configurada (01/01/2027).
    /// </summary>
    public class PluggyBackgroundService : BackgroundService
    {
        private static readonly TimeSpan AtrasoInicial = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan IntervaloVerificacao = TimeSpan.FromHours(1);

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ConfiguracaoPluggy _config;
        private readonly ILogger<PluggyBackgroundService> _logger;

        public PluggyBackgroundService(
            IServiceScopeFactory scopeFactory,
            ConfiguracaoPluggy config,
            ILogger<PluggyBackgroundService> logger)
        {
            _scopeFactory = scopeFactory;
            _config = config;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try
            {
                await Task.Delay(AtrasoInicial, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            while (!stoppingToken.IsCancellationRequested)
            {
                await ExecutarCicloVerificacaoAsync(stoppingToken);

                try
                {
                    await Task.Delay(IntervaloVerificacao, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        public async Task ExecutarCicloVerificacaoAsync(CancellationToken ct = default)
        {
            if (!_config.TemCredenciais) return;

            bool sincronizarCarteira = _config.DeveSincronizarCarteiraAgora();
            bool sincronizarDespesas = _config.DeveSincronizarCartaoAgora();

            if (!sincronizarCarteira && !sincronizarDespesas) return;

            using var scope = _scopeFactory.CreateScope();

            if (sincronizarCarteira)
            {
                try
                {
                    var carteiraService = scope.ServiceProvider.GetRequiredService<PluggyCarteiraService>();
                    var res = await carteiraService.AplicarSincronizacaoAsync(new PluggySincronizarRequestDto
                    {
                        Visao = "Casal",
                        AtualizarPrecoMedioExistente = false,
                        RemoverAusentes = false,
                        IncluirAcoes = true,
                        IncluirFiis = true,
                        IncluirEtfsBdrs = true,
                        IncluirRendaFixa = false
                    }, ct);

                    _logger.LogInformation("[Meu Pluggy - Carteira] {Mensagem}", res.Mensagem);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "[Meu Pluggy - Carteira] Erro na atualização automática da carteira.");
                }
            }

            if (sincronizarDespesas)
            {
                try
                {
                    var financeiroService = scope.ServiceProvider.GetRequiredService<PluggyFinanceiroService>();
                    var res = await financeiroService.SincronizarDespesasAutomaticoAsync(ct: ct);

                    _logger.LogInformation("[Meu Pluggy - Despesas Automáticas] {Mensagem}", res.Mensagem);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "[Meu Pluggy - Despesas Automáticas] Erro ao sincronizar despesas automaticamente.");
                }
            }
        }
    }
}
