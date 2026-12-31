using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Acoes_Fiis.DTOs.Pluggy
{
    // ===== Contratos da API oficial Pluggy: /accounts e /v2/transactions =====

    public class PluggyAccountsResponseDto
    {
        [JsonPropertyName("results")]
        public List<PluggyAccountDto> Results { get; set; } = new();
    }

    public class PluggyAccountDto
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("itemId")]
        public string? ItemId { get; set; }

        /// <summary>BANK | CREDIT</summary>
        [JsonPropertyName("type")]
        public string? Type { get; set; }

        /// <summary>CHECKING_ACCOUNT | SAVINGS_ACCOUNT | CREDIT_CARD</summary>
        [JsonPropertyName("subtype")]
        public string? Subtype { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("marketingName")]
        public string? MarketingName { get; set; }

        [JsonPropertyName("number")]
        public string? Number { get; set; }

        [JsonPropertyName("balance")]
        public decimal? Balance { get; set; }

        [JsonPropertyName("currencyCode")]
        public string? CurrencyCode { get; set; }
    }

    public class PluggyTransactionDto
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("accountId")]
        public string? AccountId { get; set; }

        [JsonPropertyName("description")]
        public string? Description { get; set; }

        [JsonPropertyName("descriptionRaw")]
        public string? DescriptionRaw { get; set; }

        [JsonPropertyName("amount")]
        public decimal Amount { get; set; }

        [JsonPropertyName("amountInAccountCurrency")]
        public decimal? AmountInAccountCurrency { get; set; }

        [JsonPropertyName("currencyCode")]
        public string? CurrencyCode { get; set; }

        [JsonPropertyName("date")]
        public DateTime Date { get; set; }

        [JsonPropertyName("category")]
        public string? Category { get; set; }

        /// <summary>DEBIT | CREDIT</summary>
        [JsonPropertyName("type")]
        public string? Type { get; set; }

        /// <summary>POSTED | PENDING</summary>
        [JsonPropertyName("status")]
        public string? Status { get; set; }

        [JsonPropertyName("operationType")]
        public string? OperationType { get; set; }
    }

    // ===== DTOs internos de prévia e importação no Controle de Gastos =====

    public class PluggyContaResumoDto
    {
        public string AccountId { get; set; } = string.Empty;
        public string Instituicao { get; set; } = string.Empty;
        public string NomeConta { get; set; } = string.Empty;
        public string Tipo { get; set; } = string.Empty; // BANK | CREDIT
        public string Subtipo { get; set; } = string.Empty;
        public decimal Saldo { get; set; }
        public string Dono { get; set; } = "Gabriel";
    }

    public class PluggyTransacaoPreviaDto
    {
        public string PluggyId { get; set; } = string.Empty;
        public DateTime Data { get; set; }
        public string Descricao { get; set; } = string.Empty;
        public decimal Valor { get; set; }
        public string Tipo { get; set; } = "Despesa"; // Entrada | Despesa
        public string Categoria { get; set; } = "Outros";
        public string Pagamento { get; set; } = "Débito";
        public string Dono { get; set; } = "Gabriel";
        public string ContaOrigem { get; set; } = string.Empty;
        public string? CategoriaPluggy { get; set; }
        public bool JaExiste { get; set; }
        public bool Selecionado { get; set; } = true;
    }

    public class PluggyPreviaTransacoesRequestDto
    {
        public string Visao { get; set; } = "Gabriel";
        public DateTime? DataInicio { get; set; }
        public DateTime? DataFim { get; set; }
        public bool IncluirEntradas { get; set; } = true;
        public bool IncluirDespesas { get; set; } = true;
        public bool IncluirCartao { get; set; } = true;
        public bool IncluirContaBancaria { get; set; } = true;
        public bool IgnorarPendentes { get; set; } = false;
    }

    public class PluggyPreviaTransacoesResultadoDto
    {
        public bool Sucesso { get; set; }
        public string? Mensagem { get; set; }
        public List<PluggyConexaoStatusDto> Conexoes { get; set; } = new();
        public List<PluggyContaResumoDto> Contas { get; set; } = new();
        public List<PluggyTransacaoPreviaDto> Transacoes { get; set; } = new();
        public List<string> AvisosConsentimento { get; set; } = new();
        public int Novas => Transacoes.FindAll(t => !t.JaExiste).Count;
        public int Duplicadas => Transacoes.FindAll(t => t.JaExiste).Count;
    }

    public class PluggyImportarTransacoesRequestDto
    {
        public string Visao { get; set; } = "Gabriel";
        public List<PluggyTransacaoPreviaDto> TransacoesSelecionadas { get; set; } = new();
    }

    public class PluggyImportarTransacoesResultadoDto
    {
        public bool Sucesso { get; set; }
        public string Mensagem { get; set; } = string.Empty;
        public int Importadas { get; set; }
        public int Atualizadas { get; set; }
        public int IgnoradasDuplicadas { get; set; }
    }
}
