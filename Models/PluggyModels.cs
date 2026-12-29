using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Acoes_Fiis.Models
{
    // ===== DTOs da API oficial Pluggy (https://api.pluggy.ai) =====

    public class PluggyAuthRequest
    {
        [JsonPropertyName("clientId")]
        public string ClientId { get; set; } = string.Empty;

        [JsonPropertyName("clientSecret")]
        public string ClientSecret { get; set; } = string.Empty;
    }

    public class PluggyAuthResponse
    {
        [JsonPropertyName("apiKey")]
        public string ApiKey { get; set; } = string.Empty;
    }

    public class PluggyErrorResponse
    {
        [JsonPropertyName("code")]
        public int? Code { get; set; }

        [JsonPropertyName("codeDescription")]
        public string? CodeDescription { get; set; }

        [JsonPropertyName("message")]
        public string? Message { get; set; }
    }

    public class PluggyConnectorDto
    {
        [JsonPropertyName("id")]
        public int Id { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("institutionUrl")]
        public string? InstitutionUrl { get; set; }

        [JsonPropertyName("imageUrl")]
        public string? ImageUrl { get; set; }

        [JsonPropertyName("primaryColor")]
        public string? PrimaryColor { get; set; }
    }

    public class PluggyItemErrorDto
    {
        [JsonPropertyName("code")]
        public string? Code { get; set; }

        [JsonPropertyName("message")]
        public string? Message { get; set; }
    }

    public class PluggyItemDto
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("status")]
        public string? Status { get; set; }

        [JsonPropertyName("executionStatus")]
        public string? ExecutionStatus { get; set; }

        [JsonPropertyName("lastUpdatedAt")]
        public DateTime? LastUpdatedAt { get; set; }

        [JsonPropertyName("consentExpiresAt")]
        public DateTime? ConsentExpiresAt { get; set; }

        [JsonPropertyName("connector")]
        public PluggyConnectorDto? Connector { get; set; }

        [JsonPropertyName("error")]
        public PluggyItemErrorDto? Error { get; set; }
    }

    public class PluggyInvestmentInstitutionDto
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("number")]
        public string? Number { get; set; }
    }

    public class PluggyInvestmentDto
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("itemId")]
        public string? ItemId { get; set; }

        [JsonPropertyName("code")]
        public string? Code { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("isin")]
        public string? Isin { get; set; }

        [JsonPropertyName("currencyCode")]
        public string? CurrencyCode { get; set; }

        [JsonPropertyName("type")]
        public string? Type { get; set; }

        [JsonPropertyName("subtype")]
        public string? Subtype { get; set; }

        [JsonPropertyName("status")]
        public string? Status { get; set; }

        [JsonPropertyName("quantity")]
        public decimal? Quantity { get; set; }

        [JsonPropertyName("value")]
        public decimal? Value { get; set; }

        [JsonPropertyName("amount")]
        public decimal? Amount { get; set; }

        [JsonPropertyName("balance")]
        public decimal? Balance { get; set; }

        [JsonPropertyName("amountOriginal")]
        public decimal? AmountOriginal { get; set; }

        [JsonPropertyName("amountProfit")]
        public decimal? AmountProfit { get; set; }

        [JsonPropertyName("amountWithdrawal")]
        public decimal? AmountWithdrawal { get; set; }

        [JsonPropertyName("rate")]
        public decimal? Rate { get; set; }

        [JsonPropertyName("rateType")]
        public string? RateType { get; set; }

        [JsonPropertyName("fixedAnnualRate")]
        public decimal? FixedAnnualRate { get; set; }

        [JsonPropertyName("annualRate")]
        public decimal? AnnualRate { get; set; }

        [JsonPropertyName("lastMonthRate")]
        public decimal? LastMonthRate { get; set; }

        [JsonPropertyName("lastTwelveMonthsRate")]
        public decimal? LastTwelveMonthsRate { get; set; }

        [JsonPropertyName("date")]
        public DateTime? Date { get; set; }

        [JsonPropertyName("dueDate")]
        public DateTime? DueDate { get; set; }

        [JsonPropertyName("issuer")]
        public string? Issuer { get; set; }

        [JsonPropertyName("institution")]
        public PluggyInvestmentInstitutionDto? Institution { get; set; }
    }

    public class PluggyCursorPageResponse<T>
    {
        [JsonPropertyName("results")]
        public List<T> Results { get; set; } = new();

        [JsonPropertyName("next")]
        public string? Next { get; set; }
    }

    // ===== ViewModels / Contratos internos da Carteira =====

    public class PluggyStatusCarteiraViewModel
    {
        public bool TemCredenciais { get; set; }
        public bool ProntoParaVisao { get; set; }
        public int QuantidadeConexoesVisao { get; set; }
        public string ClientId { get; set; } = string.Empty;
        public string BaseUrl { get; set; } = "https://api.pluggy.ai";
        public string ItensGabrielTexto { get; set; } = string.Empty;
        public string ItensElaTexto { get; set; } = string.Empty;
        public string ItensCasalTexto { get; set; } = string.Empty;
        public DateTime? UltimaSincronizacao { get; set; }
    }

    public class PluggyConexaoStatusDto
    {
        public string ItemId { get; set; } = string.Empty;
        public string Dono { get; set; } = "Gabriel";
        public string Instituicao { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public DateTime? UltimaAtualizacao { get; set; }
        public DateTime? ConsentimentoExpiraEm { get; set; }
        public bool AutorizacaoExpirada { get; set; }
        public bool Sucesso { get; set; }
        public string? Mensagem { get; set; }
    }

    public class PluggyAtivoPreviaDto
    {
        public string Ticker { get; set; } = string.Empty;
        public string Nome { get; set; } = string.Empty;
        public string TipoAtivo { get; set; } = "Acao"; // Acao | Fii | Geral | RendaFixa
        public string ClasseAtivo { get; set; } = "Ação"; // Ação | FII | ETF | BDR | Renda Fixa | Outros
        public string SubtipoPluggy { get; set; } = string.Empty;
        public string Dono { get; set; } = "Gabriel";
        public string Moeda { get; set; } = "BRL";
        public int QuantidadeAtual { get; set; }
        public int QuantidadePluggy { get; set; }
        public decimal PrecoMedioAtual { get; set; }
        public decimal PrecoMedioPluggy { get; set; }
        public bool TemPrecoMedioPluggy { get; set; }
        public decimal PrecoAtualPluggy { get; set; }
        public decimal SaldoPluggy { get; set; }
        public decimal? TaxaRentabilidadePluggy { get; set; }
        public string AcaoSugerida { get; set; } = "Novo"; // Novo | Atualizar | Igual
        public bool Selecionado { get; set; } = true;
    }

    public class PluggyPreviaRequest
    {
        public string Visao { get; set; } = "Gabriel";
        public bool IncluirAcoes { get; set; } = true;
        public bool IncluirFiis { get; set; } = true;
        public bool IncluirEtfsBdrs { get; set; } = true;
        public bool IncluirRendaFixa { get; set; } = false;
    }

    public class PluggyPreviaResultado
    {
        public bool Sucesso { get; set; }
        public string? Mensagem { get; set; }
        public List<PluggyConexaoStatusDto> Conexoes { get; set; } = new();
        public List<PluggyAtivoPreviaDto> Ativos { get; set; } = new();
        public int TotalIgnorados { get; set; }
        public int Novos => Ativos.FindAll(a => a.AcaoSugerida == "Novo").Count;
        public int Atualizaveis => Ativos.FindAll(a => a.AcaoSugerida == "Atualizar").Count;
        public int Iguais => Ativos.FindAll(a => a.AcaoSugerida == "Igual").Count;
    }

    public class PluggySincronizarRequest
    {
        public string Visao { get; set; } = "Gabriel";
        public bool AtualizarPrecoMedioExistente { get; set; } = false;
        public bool RemoverAusentes { get; set; } = false;
        public bool IncluirAcoes { get; set; } = true;
        public bool IncluirFiis { get; set; } = true;
        public bool IncluirEtfsBdrs { get; set; } = true;
        public bool IncluirRendaFixa { get; set; } = false;
        public List<PluggyAtivoPreviaDto>? AtivosSelecionados { get; set; }
    }

    public class PluggySincronizarResultado
    {
        public bool Sucesso { get; set; }
        public string Mensagem { get; set; } = string.Empty;
        public int Inseridos { get; set; }
        public int Atualizados { get; set; }
        public int Removidos { get; set; }
        public int CotacoesAtualizadas { get; set; }
    }

    public class PluggySalvarConfigRequest
    {
        public string ClientId { get; set; } = string.Empty;
        public string? ClientSecret { get; set; }
        public string? BaseUrl { get; set; }
        public string? ItensGabriel { get; set; }
        public string? ItensEla { get; set; }
        public string? ItensCasal { get; set; }
    }
}
