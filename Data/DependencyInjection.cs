using System;
using Acoes_Fiis.DAOs;
using Acoes_Fiis.DAOs.Interfaces;
using Acoes_Fiis.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Acoes_Fiis.Data
{
    /// <summary>
    /// Registro centralizado de DAOs, Services e integrações externas da aplicação.
    /// </summary>
    public static class DependencyInjection
    {
        public static IServiceCollection AddCamadasAplicacao(
            this IServiceCollection services,
            string contentRootPath)
        {
            // Cache em memória
            services.AddMemoryCache();

            // Configurações externas
            services.AddSingleton(sp =>
                new ConfiguracaoPluggy(sp.GetRequiredService<IConfiguration>(), contentRootPath));

            // Camada DAO (Acesso a Dados)
            services.AddScoped<ISaudeDao, SaudeDao>();
            services.AddScoped<ICarteiraDao, CarteiraDao>();
            services.AddScoped<IAtivoReferenciaDao, AtivoReferenciaDao>();
            services.AddScoped<IFinanceiroDao, FinanceiroDao>();

            // Camada Service (Regras de Negócio e Clientes HTTP)
            services.AddHttpClient<PluggyService>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(45);
            });
            services.AddScoped<PluggyCarteiraService>();
            services.AddScoped<PluggyFinanceiroService>();
            services.AddScoped<SaudeService>();
            services.AddScoped<AlertaMenuService>();
            services.AddScoped<FinanciamentoService>();
            services.AddScoped<PainelService>();

            // Serviços em segundo plano
            services.AddHostedService<AtivosBackgroundService>();
            services.AddHostedService<BackupBackgroundService>();
            services.AddHostedService<PluggyBackgroundService>();

            return services;
        }
    }
}
