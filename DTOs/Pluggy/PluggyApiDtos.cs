using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Acoes_Fiis.DTOs.Pluggy
{
    public class PluggyAuthRequestDto
    {
        [JsonPropertyName("clientId")]
        public string ClientId { get; set; } = string.Empty;

        [JsonPropertyName("clientSecret")]
        public string ClientSecret { get; set; } = string.Empty;
    }

    public class PluggyAuthResponseDto
    {
        [JsonPropertyName("apiKey")]
        public string ApiKey { get; set; } = string.Empty;
    }

    public class PluggyErrorResponseDto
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

    public class PluggyCursorPageResponseDto<T>
    {
        [JsonPropertyName("results")]
        public List<T> Results { get; set; } = new();

        [JsonPropertyName("next")]
        public string? Next { get; set; }
    }
}
