using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;

namespace Acoes_Fiis.Data
{
    public class PluggyConexaoItem
    {
        public string ItemId { get; set; } = string.Empty;
        public string Dono { get; set; } = "Gabriel";
    }

    public class PluggyLocalFileModel
    {
        public PluggyLocalSection Pluggy { get; set; } = new();
    }

    public class PluggyLocalSection
    {
        public string? BaseUrl { get; set; }
        public string? ClientId { get; set; }
        public string? ClientSecret { get; set; }
        public string? ClientIdEla { get; set; }
        public string? ClientSecretEla { get; set; }
        public Dictionary<string, List<string>> Conexoes { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public DateTime? UltimaSincronizacao { get; set; }
        public DateTime? UltimaSincronizacaoCartao { get; set; }
        public bool? SincronizacaoAutomaticaCarteiraAtiva { get; set; }
        public int? IntervaloDiasCarteira { get; set; }
        public bool? SincronizacaoAutomaticaCartaoAtiva { get; set; }
        public int? IntervaloHorasCartao { get; set; }
        public string? UltimoResumoCartao { get; set; }
    }

    /// <summary>
    /// Le e persiste a configuracao da integracao Meu Pluggy.
    /// Ordem de precedencia: pluggy.json -> pluggy.local.json (ignorado no git) -> UserSecrets -> Variaveis de ambiente.
    /// </summary>
    public class ConfiguracaoPluggy
    {
        public const string UrlPadrao = "https://api.pluggy.ai";
        public const int IntervaloDiasCarteiraPadrao = 1;
        public const int IntervaloHorasCartaoPadrao = 6;
        public static readonly DateTime DataInicioFinanceiroPadrao = new(2027, 1, 1);

        private readonly IConfiguration _configuration;
        private readonly string _caminhoArquivoLocal;
        private readonly SemaphoreSlim _lock = new(1, 1);

        public ConfiguracaoPluggy(IConfiguration configuration, string contentRootPath)
        {
            _configuration = configuration;
            _caminhoArquivoLocal = Path.Combine(contentRootPath, "pluggy.local.json");
        }

        public string BaseUrl
        {
            get
            {
                var valor = _configuration["Pluggy:BaseUrl"]?.Trim();
                return string.IsNullOrWhiteSpace(valor) ? UrlPadrao : valor.TrimEnd('/');
            }
        }

        public string ClientId => _configuration["Pluggy:ClientId"]?.Trim() ?? string.Empty;

        public string ClientSecret => _configuration["Pluggy:ClientSecret"]?.Trim() ?? string.Empty;

        public string ClientIdEla => _configuration["Pluggy:ClientIdEla"]?.Trim() ?? string.Empty;

        public string ClientSecretEla => _configuration["Pluggy:ClientSecretEla"]?.Trim() ?? string.Empty;

        public bool TemCredenciaisGabriel => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);

        public bool TemCredenciaisEla => !string.IsNullOrWhiteSpace(ClientIdEla) && !string.IsNullOrWhiteSpace(ClientSecretEla);

        public bool TemCredenciais => TemCredenciaisGabriel || TemCredenciaisEla;

        /// <summary>
        /// Retorna o par (ClientId, ClientSecret) adequado para o dono informado.
        /// Para "Ela" (Suely), usa ClientIdEla/ClientSecretEla se configurados; caso contrário usa as credenciais principais.
        /// </summary>
        public (string ClientId, string ClientSecret) ObterCredenciais(string? dono)
        {
            if (string.Equals(dono, "Ela", StringComparison.OrdinalIgnoreCase) && TemCredenciaisEla)
                return (ClientIdEla, ClientSecretEla);

            if (TemCredenciaisGabriel)
                return (ClientId, ClientSecret);

            if (TemCredenciaisEla)
                return (ClientIdEla, ClientSecretEla);

            return (string.Empty, string.Empty);
        }

        public bool TemCredenciaisParaDono(string? dono)
        {
            var (id, secret) = ObterCredenciais(dono);
            return !string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(secret);
        }

        public bool SincronizacaoAutomaticaCarteiraAtiva =>
            bool.TryParse(_configuration["Pluggy:SincronizacaoAutomaticaCarteiraAtiva"], out var v) ? v : true;

        public int IntervaloDiasCarteira =>
            int.TryParse(_configuration["Pluggy:IntervaloDiasCarteira"], out var d) && d >= 1 ? d : IntervaloDiasCarteiraPadrao;

        public bool SincronizacaoAutomaticaCartaoAtiva =>
            bool.TryParse(_configuration["Pluggy:SincronizacaoAutomaticaCartaoAtiva"], out var v) ? v : true;

        public int IntervaloHorasCartao =>
            int.TryParse(_configuration["Pluggy:IntervaloHorasCartao"], out var h) && h >= 1 ? h : IntervaloHorasCartaoPadrao;

        public DateTime DataInicioSincronizacaoFinanceiro
        {
            get
            {
                var raw = _configuration["Pluggy:DataInicioSincronizacaoFinanceiro"];
                return DateTime.TryParse(raw, out var dt) ? dt.Date : DataInicioFinanceiroPadrao;
            }
        }

        public DateTime? UltimaSincronizacao
        {
            get
            {
                var raw = _configuration["Pluggy:UltimaSincronizacao"];
                if (DateTime.TryParse(raw, out var dt)) return dt;

                var local = LerArquivoLocalSeguro();
                return local?.Pluggy?.UltimaSincronizacao;
            }
        }

        public DateTime? UltimaSincronizacaoCartao
        {
            get
            {
                var raw = _configuration["Pluggy:UltimaSincronizacaoCartao"];
                if (DateTime.TryParse(raw, out var dt)) return dt;

                var local = LerArquivoLocalSeguro();
                return local?.Pluggy?.UltimaSincronizacaoCartao;
            }
        }

        public string? UltimoResumoCartao =>
            _configuration["Pluggy:UltimoResumoCartao"] ?? LerArquivoLocalSeguro()?.Pluggy?.UltimoResumoCartao;

        public bool DeveSincronizarCarteiraAgora()
        {
            if (!TemCredenciais || !SincronizacaoAutomaticaCarteiraAtiva) return false;
            if (ObterConexoesParaVisao("Casal").Count == 0) return false;

            var ultima = UltimaSincronizacao;
            return !ultima.HasValue || (DateTime.Now - ultima.Value) >= TimeSpan.FromDays(IntervaloDiasCarteira);
        }

        public bool DeveSincronizarCartaoAgora()
        {
            if (!TemCredenciais || !SincronizacaoAutomaticaCartaoAtiva) return false;
            if (ObterConexoesParaVisao("Casal").Count == 0) return false;
            if (DateTime.Today < DataInicioSincronizacaoFinanceiro) return false;

            var ultima = UltimaSincronizacaoCartao;
            return !ultima.HasValue || (DateTime.Now - ultima.Value) >= TimeSpan.FromHours(IntervaloHorasCartao);
        }

        public List<string> ObterItemIdsDiretos(string dono)
        {
            var secao = _configuration.GetSection($"Pluggy:Conexoes:{dono}");
            var lista = secao.Get<List<string>>() ?? new List<string>();

            // Tambem aceita string separada por virgula/ponto-e-virgula (ex.: via env var Pluggy__Conexoes__Gabriel)
            var valorUnico = secao.Value;
            if (!string.IsNullOrWhiteSpace(valorUnico))
            {
                lista.AddRange(SepararIds(valorUnico));
            }

            return lista
                .SelectMany(SepararIds)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>
        /// Retorna os ItemIds aplicaveis a visao selecionada, preservando o Dono de cada conexao.
        /// </summary>
        public List<PluggyConexaoItem> ObterConexoesParaVisao(string visao)
        {
            var resultado = new List<PluggyConexaoItem>();
            var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void Adicionar(string dono)
            {
                foreach (var id in ObterItemIdsDiretos(dono))
                {
                    if (vistos.Add(id))
                    {
                        resultado.Add(new PluggyConexaoItem { ItemId = id, Dono = dono });
                    }
                }
            }

            if (visao == "Casal")
            {
                Adicionar("Gabriel");
                Adicionar("Ela");
                Adicionar("Casal");
            }
            else if (visao == "Ela")
            {
                Adicionar("Ela");
                Adicionar("Casal");
            }
            else
            {
                Adicionar("Gabriel");
                Adicionar("Casal");
            }

            return resultado;
        }

        public bool EstaProntoParaVisao(string visao)
        {
            var conexoes = ObterConexoesParaVisao(visao);
            return conexoes.Any(c => TemCredenciaisParaDono(c.Dono));
        }

        public async Task SalvarConfiguracaoLocalAsync(
            string? clientId,
            string? clientSecret,
            IEnumerable<string>? itensGabriel,
            IEnumerable<string>? itensEla,
            IEnumerable<string>? itensCasal,
            string? baseUrl = null,
            string? clientIdEla = null,
            string? clientSecretEla = null)
        {
            await _lock.WaitAsync();
            try
            {
                var atual = LerArquivoLocalSeguro() ?? new PluggyLocalFileModel();
                var sec = atual.Pluggy ?? new PluggyLocalSection();

                if (!string.IsNullOrWhiteSpace(baseUrl))
                {
                    sec.BaseUrl = baseUrl.Trim().TrimEnd('/');
                }
                else if (string.IsNullOrWhiteSpace(sec.BaseUrl))
                {
                    sec.BaseUrl = UrlPadrao;
                }

                // Atualiza credenciais do Gabriel somente quando informadas no payload
                if (clientId != null)
                {
                    sec.ClientId = clientId.Trim();
                    if (string.IsNullOrWhiteSpace(sec.ClientId))
                    {
                        sec.ClientSecret = string.Empty;
                    }
                }
                if (!string.IsNullOrWhiteSpace(clientSecret))
                {
                    sec.ClientSecret = clientSecret.Trim();
                }

                // Atualiza credenciais da Suely somente quando informadas no payload
                if (clientIdEla != null)
                {
                    sec.ClientIdEla = clientIdEla.Trim();
                    if (string.IsNullOrWhiteSpace(sec.ClientIdEla))
                    {
                        sec.ClientSecretEla = string.Empty;
                    }
                }
                if (!string.IsNullOrWhiteSpace(clientSecretEla))
                {
                    sec.ClientSecretEla = clientSecretEla.Trim();
                }

                sec.Conexoes ??= new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                if (itensGabriel != null) sec.Conexoes["Gabriel"] = NormalizarListaIds(itensGabriel);
                else if (!sec.Conexoes.ContainsKey("Gabriel")) sec.Conexoes["Gabriel"] = ObterItemIdsDiretos("Gabriel");

                if (itensEla != null) sec.Conexoes["Ela"] = NormalizarListaIds(itensEla);
                else if (!sec.Conexoes.ContainsKey("Ela")) sec.Conexoes["Ela"] = ObterItemIdsDiretos("Ela");

                if (itensCasal != null) sec.Conexoes["Casal"] = NormalizarListaIds(itensCasal);
                else if (!sec.Conexoes.ContainsKey("Casal")) sec.Conexoes["Casal"] = ObterItemIdsDiretos("Casal");

                atual.Pluggy = sec;
                await EscreverArquivoLocalAsync(atual);
                RecarregarConfiguracao();
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task RegistrarUltimaSincronizacaoAsync(DateTime quando)
        {
            await _lock.WaitAsync();
            try
            {
                var atual = LerArquivoLocalSeguro() ?? new PluggyLocalFileModel();
                atual.Pluggy ??= new PluggyLocalSection();

                if (string.IsNullOrWhiteSpace(atual.Pluggy.BaseUrl))
                    atual.Pluggy.BaseUrl = BaseUrl;

                if (string.IsNullOrWhiteSpace(atual.Pluggy.ClientId) && !string.IsNullOrWhiteSpace(ClientId))
                    atual.Pluggy.ClientId = ClientId;

                if (atual.Pluggy.Conexoes == null || atual.Pluggy.Conexoes.Count == 0)
                {
                    atual.Pluggy.Conexoes = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["Gabriel"] = ObterItemIdsDiretos("Gabriel"),
                        ["Ela"] = ObterItemIdsDiretos("Ela"),
                        ["Casal"] = ObterItemIdsDiretos("Casal")
                    };
                }

                atual.Pluggy.UltimaSincronizacao = quando;
                await EscreverArquivoLocalAsync(atual);
                RecarregarConfiguracao();
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task RegistrarUltimaSincronizacaoCartaoAsync(DateTime quando, string? resumo = null)
        {
            await _lock.WaitAsync();
            try
            {
                var atual = LerArquivoLocalSeguro() ?? new PluggyLocalFileModel();
                atual.Pluggy ??= new PluggyLocalSection();

                if (string.IsNullOrWhiteSpace(atual.Pluggy.BaseUrl))
                    atual.Pluggy.BaseUrl = BaseUrl;

                if (string.IsNullOrWhiteSpace(atual.Pluggy.ClientId) && !string.IsNullOrWhiteSpace(ClientId))
                    atual.Pluggy.ClientId = ClientId;

                if (atual.Pluggy.Conexoes == null || atual.Pluggy.Conexoes.Count == 0)
                {
                    atual.Pluggy.Conexoes = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["Gabriel"] = ObterItemIdsDiretos("Gabriel"),
                        ["Ela"] = ObterItemIdsDiretos("Ela"),
                        ["Casal"] = ObterItemIdsDiretos("Casal")
                    };
                }

                atual.Pluggy.UltimaSincronizacaoCartao = quando;
                if (!string.IsNullOrWhiteSpace(resumo))
                    atual.Pluggy.UltimoResumoCartao = resumo;

                await EscreverArquivoLocalAsync(atual);
                RecarregarConfiguracao();
            }
            finally
            {
                _lock.Release();
            }
        }

        public static List<string> SepararIds(string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto)) return new List<string>();

            return texto
                .Split(new[] { ',', ';', '\n', '\r', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim())
                .Where(x => x.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static List<string> NormalizarListaIds(IEnumerable<string>? ids)
        {
            if (ids == null) return new List<string>();
            return ids
                .SelectMany(SepararIds)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private PluggyLocalFileModel? LerArquivoLocalSeguro()
        {
            try
            {
                if (!File.Exists(_caminhoArquivoLocal)) return null;
                var json = File.ReadAllText(_caminhoArquivoLocal);
                return JsonSerializer.Deserialize<PluggyLocalFileModel>(json, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true,
                    ReadCommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true
                });
            }
            catch
            {
                return null;
            }
        }

        private async Task EscreverArquivoLocalAsync(PluggyLocalFileModel modelo)
        {
            var json = JsonSerializer.Serialize(modelo, new JsonSerializerOptions
            {
                WriteIndented = true,
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
            });
            await File.WriteAllTextAsync(_caminhoArquivoLocal, json);
        }

        private void RecarregarConfiguracao()
        {
            if (_configuration is IConfigurationRoot root)
            {
                root.Reload();
            }
        }
    }
}
