using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Acoes_Fiis.Data;
using Acoes_Fiis.DTOs.Pluggy;

namespace Acoes_Fiis.Services
{
    public class PluggyApiException : Exception
    {
        public HttpStatusCode? StatusCode { get; }
        public string? CodeDescription { get; }

        public PluggyApiException(string message, HttpStatusCode? statusCode = null, string? codeDescription = null)
            : base(message)
        {
            StatusCode = statusCode;
            CodeDescription = codeDescription;
        }
    }

    /// <summary>
    /// Cliente HTTP para a API oficial da Pluggy / Meu Pluggy (https://api.pluggy.ai).
    /// Autentica via POST /auth, reutiliza o X-API-KEY por ~1h45 e consome /items/{id} e /v2/investments.
    /// </summary>
    public class PluggyService
    {
        private const int MaxPaginasSeguranca = 50;
        private static readonly TimeSpan DuracaoCacheApiKey = TimeSpan.FromMinutes(105);

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly HttpClient _http;
        private readonly ConfiguracaoPluggy _config;

        private static readonly SemaphoreSlim _authLock = new(1, 1);
        private static readonly Dictionary<string, (string ApiKey, DateTime ExpiresUtc)> _tokenCache = new(StringComparer.Ordinal);

        public PluggyService(HttpClient http, ConfiguracaoPluggy config)
        {
            _http = http;
            _config = config;
        }

        public void InvalidarCacheToken()
        {
            _authLock.Wait();
            try
            {
                _tokenCache.Clear();
            }
            finally
            {
                _authLock.Release();
            }
        }

        public async Task<string> ObterApiKeyAsync(bool forcarRenovacao = false, CancellationToken ct = default, string? dono = null)
        {
            var (clientId, clientSecret) = _config.ObterCredenciais(dono);

            if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
            {
                string alvo = string.Equals(dono, "Ela", StringComparison.OrdinalIgnoreCase) ? "Suely" : "Gabriel";
                throw new PluggyApiException(
                    $"Credenciais do Meu Pluggy ({alvo}) não configuradas. Informe o Client ID e o Client Secret na aba Configurar API.");
            }

            var credHash = $"{_config.BaseUrl}|{clientId}|{clientSecret}";

            await _authLock.WaitAsync(ct);
            try
            {
                if (!forcarRenovacao
                    && _tokenCache.TryGetValue(credHash, out var cached)
                    && !string.IsNullOrWhiteSpace(cached.ApiKey)
                    && DateTime.UtcNow < cached.ExpiresUtc)
                {
                    return cached.ApiKey;
                }

                var url = $"{_config.BaseUrl}/auth";
                using var response = await _http.PostAsJsonAsync(url, new PluggyAuthRequestDto
                {
                    ClientId = clientId,
                    ClientSecret = clientSecret
                }, JsonOptions, ct);

                if (!response.IsSuccessStatusCode)
                {
                    throw await CriarExcecaoAsync(response, "autenticar no Meu Pluggy", ct);
                }

                var auth = await response.Content.ReadFromJsonAsync<PluggyAuthResponseDto>(JsonOptions, ct);
                if (auth == null || string.IsNullOrWhiteSpace(auth.ApiKey))
                {
                    throw new PluggyApiException("A API da Pluggy não retornou um apiKey válido.");
                }

                _tokenCache[credHash] = (auth.ApiKey, DateTime.UtcNow.Add(DuracaoCacheApiKey));
                return auth.ApiKey;
            }
            finally
            {
                _authLock.Release();
            }
        }

        public async Task<PluggyItemDto> ObterItemAsync(string itemId, CancellationToken ct = default, string? dono = null)
        {
            if (string.IsNullOrWhiteSpace(itemId))
                throw new PluggyApiException("Item ID não informado.");

            var url = $"{_config.BaseUrl}/items/{Uri.EscapeDataString(itemId.Trim())}";
            var item = await EnviarGetAutenticadoAsync<PluggyItemDto>(url, $"consultar conexão {itemId}", dono, ct);
            return item ?? throw new PluggyApiException($"Conexão {itemId} retornou resposta vazia.");
        }

        /// <summary>
        /// Lista todos os investimentos de um item usando o endpoint v2 paginado por cursor (GET /v2/investments).
        /// </summary>
        public async Task<List<PluggyInvestmentDto>> ListarInvestimentosAsync(
            string itemId,
            string? typeFilter = null,
            CancellationToken ct = default,
            string? dono = null)
        {
            if (string.IsNullOrWhiteSpace(itemId))
                throw new PluggyApiException("Item ID não informado.");

            var todos = new List<PluggyInvestmentDto>();
            var query = $"?itemId={Uri.EscapeDataString(itemId.Trim())}";
            if (!string.IsNullOrWhiteSpace(typeFilter))
            {
                query += $"&type={Uri.EscapeDataString(typeFilter.Trim().ToUpperInvariant())}";
            }

            string? proximo = query;
            int pagina = 0;

            while (!string.IsNullOrWhiteSpace(proximo) && pagina < MaxPaginasSeguranca)
            {
                pagina++;
                string url = MontarUrlPaginada("/v2/investments", proximo);
                var page = await EnviarGetAutenticadoAsync<PluggyCursorPageResponseDto<PluggyInvestmentDto>>(
                    url,
                    $"buscar investimentos do item {itemId}",
                    dono,
                    ct);

                if (page?.Results != null && page.Results.Count > 0)
                {
                    todos.AddRange(page.Results);
                }

                proximo = page?.Next;
            }

            return todos;
        }

        /// <summary>
        /// Lista as contas bancárias e cartões de crédito de uma conexão (GET /accounts?itemId=...).
        /// </summary>
        public async Task<List<PluggyAccountDto>> ListarContasAsync(string itemId, CancellationToken ct = default, string? dono = null)
        {
            if (string.IsNullOrWhiteSpace(itemId))
                throw new PluggyApiException("Item ID não informado.");

            var url = $"{_config.BaseUrl}/accounts?itemId={Uri.EscapeDataString(itemId.Trim())}";
            var resp = await EnviarGetAutenticadoAsync<PluggyAccountsResponseDto>(
                url,
                $"buscar contas do item {itemId}",
                dono,
                ct);

            return resp?.Results ?? new List<PluggyAccountDto>();
        }

        /// <summary>
        /// Lista transações de uma conta ou cartão usando o endpoint v2 paginado por cursor (GET /v2/transactions).
        /// </summary>
        public async Task<List<PluggyTransactionDto>> ListarTransacoesAsync(
            string accountId,
            DateTime? dateFrom = null,
            DateTime? dateTo = null,
            CancellationToken ct = default,
            string? dono = null)
        {
            if (string.IsNullOrWhiteSpace(accountId))
                throw new PluggyApiException("Account ID não informado.");

            var todos = new List<PluggyTransactionDto>();
            var query = $"?accountId={Uri.EscapeDataString(accountId.Trim())}";
            if (dateFrom.HasValue)
            {
                query += $"&dateFrom={dateFrom.Value:yyyy-MM-dd}";
            }
            if (dateTo.HasValue)
            {
                query += $"&dateTo={dateTo.Value:yyyy-MM-dd}";
            }

            string? proximo = query;
            int pagina = 0;

            while (!string.IsNullOrWhiteSpace(proximo) && pagina < MaxPaginasSeguranca)
            {
                pagina++;
                string url = MontarUrlPaginada("/v2/transactions", proximo);
                var page = await EnviarGetAutenticadoAsync<PluggyCursorPageResponseDto<PluggyTransactionDto>>(
                    url,
                    $"buscar transações da conta {accountId}",
                    dono,
                    ct);

                if (page?.Results != null && page.Results.Count > 0)
                {
                    todos.AddRange(page.Results);
                }

                proximo = page?.Next;
            }

            return todos;
        }

        private string MontarUrlPaginada(string endpointPath, string nextOrQuery)
        {
            if (nextOrQuery.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || nextOrQuery.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return nextOrQuery;
            }

            if (nextOrQuery.StartsWith("/"))
            {
                return $"{_config.BaseUrl}{nextOrQuery}";
            }

            if (nextOrQuery.StartsWith("?"))
            {
                return $"{_config.BaseUrl}{endpointPath}{nextOrQuery}";
            }

            return $"{_config.BaseUrl}{endpointPath}?{nextOrQuery}";
        }

        private async Task<T?> EnviarGetAutenticadoAsync<T>(string url, string operacao, string? dono, CancellationToken ct)
        {
            var apiKey = await ObterApiKeyAsync(forcarRenovacao: false, ct, dono);
            using var firstResp = await ExecutarGetAsync(url, apiKey, ct);

            if (firstResp.StatusCode == HttpStatusCode.Unauthorized)
            {
                // Token pode ter expirado antes do cache local: renova uma vez e tenta novamente
                apiKey = await ObterApiKeyAsync(forcarRenovacao: true, ct, dono);
                using var retryResp = await ExecutarGetAsync(url, apiKey, ct);
                if (!retryResp.IsSuccessStatusCode)
                {
                    throw await CriarExcecaoAsync(retryResp, operacao, ct);
                }
                return await retryResp.Content.ReadFromJsonAsync<T>(JsonOptions, ct);
            }

            if (!firstResp.IsSuccessStatusCode)
            {
                throw await CriarExcecaoAsync(firstResp, operacao, ct);
            }

            return await firstResp.Content.ReadFromJsonAsync<T>(JsonOptions, ct);
        }

        private async Task<HttpResponseMessage> ExecutarGetAsync(string url, string apiKey, CancellationToken ct)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Add("X-API-KEY", apiKey);
            req.Headers.Add("Accept", "application/json");
            return await _http.SendAsync(req, ct);
        }

        private static async Task<PluggyApiException> CriarExcecaoAsync(
            HttpResponseMessage response,
            string operacao,
            CancellationToken ct)
        {
            string? body = null;
            PluggyErrorResponseDto? err = null;
            try
            {
                body = await response.Content.ReadAsStringAsync(ct);
                if (!string.IsNullOrWhiteSpace(body))
                {
                    err = JsonSerializer.Deserialize<PluggyErrorResponseDto>(body, JsonOptions);
                }
            }
            catch
            {
                // Ignora erro de parse de corpo não-JSON
            }

            string? codeDesc = err?.CodeDescription;
            string detalhe = err?.Message ?? (string.IsNullOrWhiteSpace(body) ? response.ReasonPhrase ?? "Erro desconhecido" : body);

            string mensagemAmigavel = response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "Credenciais inválidas ou expiradas no Meu Pluggy (Client ID / Client Secret).",
                HttpStatusCode.Forbidden => "Acesso negado pela API Pluggy. Verifique se o Item ID está compartilhado no Acesso à API do Meu Pluggy.",
                HttpStatusCode.NotFound => "Item ID não encontrado na Pluggy. Confirme o identificador copiado do Meu Pluggy.",
                (HttpStatusCode)429 => "Limite de requisições da API Pluggy atingido. Aguarde alguns instantes e tente novamente.",
                _ => $"Erro ao {operacao} (HTTP {(int)response.StatusCode}): {detalhe}"
            };

            if (string.Equals(codeDesc, "USER_AUTHORIZATION_EXPIRED", StringComparison.OrdinalIgnoreCase))
            {
                mensagemAmigavel = "A autorização do Meu Pluggy expirou. Renove o consentimento em https://meu.pluggy.ai e tente novamente.";
            }

            return new PluggyApiException(mensagemAmigavel, response.StatusCode, codeDesc);
        }
    }
}
