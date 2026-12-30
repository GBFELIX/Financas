using Acoes_Fiis.Data;
using Acoes_Fiis.Services;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Globalization;
using static System.Runtime.InteropServices.JavaScript.JSType;

//AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
var builder = WebApplication.CreateBuilder(args);

// banco.json = central de comando do banco (Banco:Modo = Local | Azure).
// pluggy.json + pluggy.local.json = configuração da API Meu Pluggy.
// Ordem importa: segredos e variáveis de ambiente vêm depois para poderem sobrescrever os arquivos.
builder.Configuration.AddJsonFile("banco.json", optional: false, reloadOnChange: false);
builder.Configuration.AddJsonFile("pluggy.json", optional: true, reloadOnChange: true);
builder.Configuration.AddJsonFile("pluggy.local.json", optional: true, reloadOnChange: true);
builder.Configuration.AddUserSecrets(typeof(ConfiguracaoBanco).Assembly, optional: true);
builder.Configuration.AddEnvironmentVariables();

var banco = ConfiguracaoBanco.Carregar(builder.Configuration);
builder.Services.AddSingleton(banco);
Console.WriteLine($"Banco de dados em uso: {banco.Modo}");

builder.Services.AddDbContext<Acoes_FiisContext>(options =>
    options.UseSqlServer(banco.ConnectionString, sql =>
    {
        // Azure SQL serverless "dorme" e acorda com falhas transitórias na primeira conexão.
        if (banco.EhAzure) sql.EnableRetryOnFailure(maxRetryCount: 5, maxRetryDelay: TimeSpan.FromSeconds(30), errorNumbersToAdd: null);
    }));

builder.Services.AddCamadasAplicacao(builder.Environment.ContentRootPath);

builder.Services.AddControllersWithViews();

var defaultCulture = new CultureInfo("pt-BR");
var supportedCultures = new[] { new System.Globalization.CultureInfo("pt-BR") };
var localizationOptions = new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(defaultCulture),
    SupportedCultures = new List<CultureInfo> { defaultCulture },
    SupportedUICultures = new List<CultureInfo> { defaultCulture }
};


var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    try
    {
        var context = services.GetRequiredService<Acoes_FiisContext>();
        context.Database.Migrate();
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Erro ao criar/atualizar o banco ({banco.Modo}): " + ex.Message);
    }
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}
app.UseRequestLocalization(localizationOptions);

app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new Microsoft.AspNetCore.Localization.RequestCulture("pt-BR"),
    SupportedCultures = supportedCultures,
    SupportedUICultures = supportedCultures
});

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthorization();

app.MapControllers();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");
app.MapControllerRoute(
    name: "controle",
    pattern: "{controller=Financeiros}/{action=Index}/{id?}");
app.MapControllerRoute(
    name: "fiis",
    pattern: "{controller=RecomendacaoFiis}/{action=Index}/{id?}");
app.MapControllerRoute(
    name: "Geral",
    pattern: "{controller=AtivoGeral}/{action=Index}/{id?}");
app.MapControllerRoute(
    name: "Acoes",
    pattern: "{controller=Recomendacaos}/{action=Index}/{id?}");
app.MapControllerRoute(
    name: "Price",
    pattern: "{controller=Prices}/{action=Index}/{id?}");

app.UseRequestLocalization(localizationOptions);

app.Run();

