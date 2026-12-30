using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Acoes_Fiis.DAOs.Interfaces;
using Acoes_Fiis.DTOs.Saude;
using Acoes_Fiis.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace Acoes_Fiis.Services
{
    public class SaudeService
    {
        public const long TamanhoMaximoArquivoBytes = 15 * 1024 * 1024; // 15 MB

        private static readonly string[] VisoesValidas = { "Gabriel", "Ela", "Casal" };
        private static readonly string[] StatusValidos = { "Agendada", "Realizada", "Cancelada" };
        private static readonly string[] TiposDocumentoValidos = { "Prontuario", "Receita", "Exame", "Atestado" };

        private static readonly Dictionary<string, string> ExtensoesPermitidas = new(StringComparer.OrdinalIgnoreCase)
        {
            [".pdf"] = "application/pdf",
            [".png"] = "image/png",
            [".jpg"] = "image/jpeg",
            [".jpeg"] = "image/jpeg",
            [".webp"] = "image/webp"
        };

        private readonly ISaudeDao _saudeDao;
        private readonly IWebHostEnvironment _env;
        private readonly AlertaMenuService? _alertaMenu;

        public SaudeService(ISaudeDao saudeDao, IWebHostEnvironment env, AlertaMenuService? alertaMenu = null)
        {
            _saudeDao = saudeDao;
            _env = env;
            _alertaMenu = alertaMenu;
        }

        public static string NormalizarVisao(string? visao)
        {
            return !string.IsNullOrWhiteSpace(visao) && VisoesValidas.Contains(visao) ? visao : "Gabriel";
        }

        public async Task<SaudeViewModel> MontarPainelAsync(string? visao, CancellationToken ct = default)
        {
            string visaoNorm = NormalizarVisao(visao);
            var todasConsultas = await _saudeDao.ListarConsultasPorVisaoAsync(visaoNorm, ct);
            var documentos = await _saudeDao.ListarDocumentosPorVisaoAsync(visaoNorm, ct);

            var agora = DateTime.Now;
            var limite15Dias = agora.AddDays(15);

            var futuras = todasConsultas
                .Where(c => c.Status == "Agendada")
                .OrderBy(c => c.DataHora)
                .ToList();

            var ultimas = todasConsultas
                .Where(c => c.Status != "Agendada")
                .OrderByDescending(c => c.DataHora)
                .ToList();

            return new SaudeViewModel
            {
                VisaoAtual = visaoNorm,
                ConsultasFuturas = futuras,
                UltimasConsultas = ultimas,
                Documentos = documentos,
                TodasConsultas = todasConsultas,
                ProximaConsulta = futuras.FirstOrDefault(c => c.DataHora >= agora.Date) ?? futuras.FirstOrDefault(),
                ConsultasProximos15Dias = futuras.Count(c => c.DataHora >= agora.Date && c.DataHora <= limite15Dias),
                TotalProntuarios = documentos.Count(d => d.Tipo == "Prontuario"),
                TotalReceitas = documentos.Count(d => d.Tipo == "Receita"),
                TotalOutrosDocumentos = documentos.Count(d => d.Tipo != "Prontuario" && d.Tipo != "Receita")
            };
        }

        public async Task<ResultadoSaudeDto> SalvarConsultaAsync(SalvarConsultaDto dto, CancellationToken ct = default)
        {
            string visao = NormalizarVisao(dto.Visao);
            string especialidade = (dto.Especialidade ?? string.Empty).Trim();

            if (string.IsNullOrWhiteSpace(especialidade) || especialidade.Length > 100)
            {
                return new ResultadoSaudeDto
                {
                    Sucesso = false,
                    Mensagem = "Informe a especialidade da consulta (até 100 caracteres).",
                    AbaDestino = "futuras"
                };
            }

            var dataHora = dto.DataHora == default ? DateTime.Now : dto.DataHora;
            string statusNormalizado = NormalizarStatus(dto.Status);
            string donoNormalizado = !string.IsNullOrWhiteSpace(dto.Dono) && VisoesValidas.Contains(dto.Dono) ? dto.Dono : visao;

            ConsultaMedica? consulta = dto.Id.HasValue && dto.Id.Value > 0
                ? await _saudeDao.ObterConsultaPorIdAsync(dto.Id.Value, incluirDocumentos: false, ct)
                : null;

            bool ehNovo = consulta == null;
            if (consulta == null)
            {
                consulta = new ConsultaMedica { DataCadastro = DateTime.Now };
                _saudeDao.AdicionarConsulta(consulta);
            }

            consulta.Especialidade = especialidade;
            consulta.Medico = LimparOpcional(dto.Medico, 120);
            consulta.Local = LimparOpcional(dto.Local, 150);
            consulta.DataHora = dataHora;
            consulta.Status = statusNormalizado;
            consulta.Motivo = LimparOpcional(dto.Motivo, 250);
            consulta.Diagnostico = LimparOpcional(dto.Diagnostico, 1000);
            consulta.Observacoes = LimparOpcional(dto.Observacoes, 1000);
            consulta.Valor = ParseDecimalOpcionalBR(dto.Valor);
            consulta.Dono = donoNormalizado;

            await _saudeDao.SalvarAlteracoesAsync(ct);
            _alertaMenu?.Invalidar();

            string mensagem = ehNovo
                ? (statusNormalizado == "Agendada"
                    ? $"Consulta de {especialidade} agendada para {dataHora:dd/MM/yyyy HH:mm}."
                    : $"Consulta de {especialidade} registrada no histórico.")
                : $"Consulta de {especialidade} atualizada com sucesso.";

            return new ResultadoSaudeDto
            {
                Sucesso = true,
                Mensagem = mensagem,
                AbaDestino = statusNormalizado == "Agendada" ? "futuras" : "ultimas"
            };
        }

        public async Task<ResultadoSaudeDto> ConcluirConsultaAsync(ConcluirConsultaDto dto, CancellationToken ct = default)
        {
            var consulta = await _saudeDao.ObterConsultaPorIdAsync(dto.Id, incluirDocumentos: false, ct);
            if (consulta == null)
            {
                return new ResultadoSaudeDto
                {
                    Sucesso = false,
                    Mensagem = "Consulta não encontrada.",
                    AbaDestino = "futuras"
                };
            }

            consulta.Status = "Realizada";
            if (!string.IsNullOrWhiteSpace(dto.Diagnostico)) consulta.Diagnostico = LimparOpcional(dto.Diagnostico, 1000);
            if (!string.IsNullOrWhiteSpace(dto.Observacoes)) consulta.Observacoes = LimparOpcional(dto.Observacoes, 1000);

            var valorDecimal = ParseDecimalOpcionalBR(dto.Valor);
            if (valorDecimal.HasValue) consulta.Valor = valorDecimal;

            await _saudeDao.SalvarAlteracoesAsync(ct);
            _alertaMenu?.Invalidar();

            return new ResultadoSaudeDto
            {
                Sucesso = true,
                Mensagem = $"Consulta de {consulta.Especialidade} marcada como realizada!",
                AbaDestino = "ultimas"
            };
        }

        public async Task<ResultadoSaudeDto> ExcluirConsultaAsync(int id, CancellationToken ct = default)
        {
            var consulta = await _saudeDao.ObterConsultaPorIdAsync(id, incluirDocumentos: true, ct);
            if (consulta == null)
            {
                return new ResultadoSaudeDto { Sucesso = false, Mensagem = "Consulta não encontrada." };
            }

            foreach (var doc in consulta.Documentos)
            {
                doc.ConsultaMedicaId = null;
            }

            string especialidade = consulta.Especialidade;
            _saudeDao.RemoverConsulta(consulta);
            await _saudeDao.SalvarAlteracoesAsync(ct);
            _alertaMenu?.Invalidar();

            return new ResultadoSaudeDto
            {
                Sucesso = true,
                Mensagem = $"Consulta de {especialidade} excluída. Eventuais prontuários/receitas foram mantidos."
            };
        }

        public async Task<ResultadoSaudeDto> SalvarDocumentoAsync(SalvarDocumentoSaudeDto dto, CancellationToken ct = default)
        {
            string visao = NormalizarVisao(dto.Visao);
            string titulo = (dto.Titulo ?? string.Empty).Trim();

            if (string.IsNullOrWhiteSpace(titulo) || titulo.Length > 150)
            {
                return new ResultadoSaudeDto
                {
                    Sucesso = false,
                    Mensagem = "Informe um título válido para o documento (até 150 caracteres).",
                    AbaDestino = "documentos"
                };
            }

            string tipoNormalizado = NormalizarTipoDocumento(dto.Tipo);
            string donoNormalizado = !string.IsNullOrWhiteSpace(dto.Dono) && VisoesValidas.Contains(dto.Dono) ? dto.Dono : visao;
            DateTime dataDoc = dto.DataDocumento == default ? DateTime.Today : dto.DataDocumento.Date;

            string? caminhoSalvo = null;
            string? nomeOriginal = null;

            if (dto.Arquivo != null && dto.Arquivo.Length > 0)
            {
                if (dto.Arquivo.Length > TamanhoMaximoArquivoBytes)
                {
                    return new ResultadoSaudeDto
                    {
                        Sucesso = false,
                        Mensagem = "O arquivo excede o limite máximo de 15 MB.",
                        AbaDestino = "documentos"
                    };
                }

                string ext = Path.GetExtension(dto.Arquivo.FileName).ToLowerInvariant();
                if (!ExtensoesPermitidas.ContainsKey(ext) || !await ValidarAssinaturaArquivoAsync(dto.Arquivo, ext))
                {
                    return new ResultadoSaudeDto
                    {
                        Sucesso = false,
                        Mensagem = "Formato não permitido. Envie PDF, PNG, JPG ou WEBP legítimo.",
                        AbaDestino = "documentos"
                    };
                }

                string pastaDestino = Path.Combine(ObterWebRootPath(), "uploads", "saude");
                Directory.CreateDirectory(pastaDestino);

                string prefixo = tipoNormalizado.ToLowerInvariant();
                string nomeArquivo = $"{donoNormalizado.ToLowerInvariant()}_{prefixo}_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N")[..8]}{ext}";
                string caminhoFisico = Path.Combine(pastaDestino, nomeArquivo);

                await using (var fs = new FileStream(caminhoFisico, FileMode.Create, FileAccess.Write, FileShare.None, 8192, useAsync: true))
                {
                    await dto.Arquivo.CopyToAsync(fs, ct);
                }

                caminhoSalvo = $"/uploads/saude/{nomeArquivo}";
                nomeOriginal = LimparOpcional(Path.GetFileName(dto.Arquivo.FileName), 200);
            }

            int? consultaId = null;
            if (dto.ConsultaMedicaId.HasValue && dto.ConsultaMedicaId.Value > 0
                && await _saudeDao.ConsultaExisteAsync(dto.ConsultaMedicaId.Value, ct))
            {
                consultaId = dto.ConsultaMedicaId.Value;
            }

            DocumentoSaude? doc = dto.Id.HasValue && dto.Id.Value > 0
                ? await _saudeDao.ObterDocumentoPorIdAsync(dto.Id.Value, somenteLeitura: false, ct)
                : null;

            bool ehNovo = doc == null;
            if (doc == null)
            {
                doc = new DocumentoSaude { DataCadastro = DateTime.Now };
                _saudeDao.AdicionarDocumento(doc);
            }

            doc.Tipo = tipoNormalizado;
            doc.Titulo = titulo;
            doc.DataDocumento = dataDoc;
            doc.Medico = LimparOpcional(dto.Medico, 120);
            doc.Especialidade = LimparOpcional(dto.Especialidade, 100);
            doc.Descricao = LimparOpcional(dto.Descricao, 2000);
            doc.ConsultaMedicaId = consultaId;
            doc.Dono = donoNormalizado;

            if (caminhoSalvo != null)
            {
                RemoverArquivoFisicoSeguro(doc.PathArquivo);
                doc.PathArquivo = caminhoSalvo;
                doc.NomeArquivoOriginal = nomeOriginal;
            }

            await _saudeDao.SalvarAlteracoesAsync(ct);

            return new ResultadoSaudeDto
            {
                Sucesso = true,
                Mensagem = ehNovo
                    ? $"{FormatarRotuloTipo(tipoNormalizado)} \"{titulo}\" guardado com sucesso."
                    : $"{FormatarRotuloTipo(tipoNormalizado)} \"{titulo}\" atualizado.",
                AbaDestino = "documentos"
            };
        }

        public async Task<ArquivoDocumentoDto?> ObterArquivoDocumentoAsync(int id, CancellationToken ct = default)
        {
            var doc = await _saudeDao.ObterDocumentoPorIdAsync(id, somenteLeitura: true, ct);
            if (doc == null || string.IsNullOrWhiteSpace(doc.PathArquivo)) return null;

            string? caminhoFisico = ResolverCaminhoSeguro(doc.PathArquivo);
            if (caminhoFisico == null || !File.Exists(caminhoFisico)) return null;

            string ext = Path.GetExtension(caminhoFisico).ToLowerInvariant();
            string contentType = ExtensoesPermitidas.TryGetValue(ext, out var mime) ? mime : "application/octet-stream";
            string nomeDownload = string.IsNullOrWhiteSpace(doc.NomeArquivoOriginal)
                ? Path.GetFileName(caminhoFisico)
                : doc.NomeArquivoOriginal;

            return new ArquivoDocumentoDto
            {
                CaminhoFisico = caminhoFisico,
                ContentType = contentType,
                NomeDownload = nomeDownload
            };
        }

        public async Task<ResultadoSaudeDto> ExcluirDocumentoAsync(int id, CancellationToken ct = default)
        {
            var doc = await _saudeDao.ObterDocumentoPorIdAsync(id, somenteLeitura: false, ct);
            if (doc == null)
            {
                return new ResultadoSaudeDto { Sucesso = false, Mensagem = "Documento não encontrado.", AbaDestino = "documentos" };
            }

            string titulo = doc.Titulo;
            RemoverArquivoFisicoSeguro(doc.PathArquivo);
            _saudeDao.RemoverDocumento(doc);
            await _saudeDao.SalvarAlteracoesAsync(ct);

            return new ResultadoSaudeDto
            {
                Sucesso = true,
                Mensagem = $"Documento \"{titulo}\" excluído.",
                AbaDestino = "documentos"
            };
        }

        private string ObterWebRootPath()
        {
            return !string.IsNullOrWhiteSpace(_env.WebRootPath)
                ? _env.WebRootPath
                : Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
        }

        private string? ResolverCaminhoSeguro(string? pathRelativo)
        {
            if (string.IsNullOrWhiteSpace(pathRelativo)) return null;
            string pastaBase = Path.GetFullPath(Path.Combine(ObterWebRootPath(), "uploads", "saude"));
            string nomeArquivo = Path.GetFileName(pathRelativo);
            if (string.IsNullOrWhiteSpace(nomeArquivo)) return null;

            string completo = Path.GetFullPath(Path.Combine(pastaBase, nomeArquivo));
            return completo.StartsWith(pastaBase, StringComparison.OrdinalIgnoreCase) ? completo : null;
        }

        private void RemoverArquivoFisicoSeguro(string? pathRelativo)
        {
            try
            {
                var caminho = ResolverCaminhoSeguro(pathRelativo);
                if (caminho != null && File.Exists(caminho))
                {
                    File.Delete(caminho);
                }
            }
            catch
            {
                // Não bloqueia exclusão do registro caso o arquivo já não exista
            }
        }

        private static async Task<bool> ValidarAssinaturaArquivoAsync(IFormFile arquivo, string ext)
        {
            var header = new byte[12];
            using var stream = arquivo.OpenReadStream();
            int lidos = await stream.ReadAsync(header, 0, header.Length);
            if (lidos < 4) return false;

            return ext switch
            {
                ".pdf" => lidos >= 5 && Encoding.ASCII.GetString(header, 0, 5) == "%PDF-",
                ".png" => lidos >= 8 && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47,
                ".jpg" or ".jpeg" => header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
                ".webp" => lidos >= 12
                    && Encoding.ASCII.GetString(header, 0, 4) == "RIFF"
                    && Encoding.ASCII.GetString(header, 8, 4) == "WEBP",
                _ => false
            };
        }

        private static string NormalizarStatus(string? status) =>
            !string.IsNullOrWhiteSpace(status) && StatusValidos.Contains(status) ? status : "Agendada";

        private static string NormalizarTipoDocumento(string? tipo) =>
            !string.IsNullOrWhiteSpace(tipo) && TiposDocumentoValidos.Contains(tipo) ? tipo : "Prontuario";

        private static decimal? ParseDecimalOpcionalBR(string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto)) return null;
            var limpo = texto.Replace("R$", "").Trim();
            if (decimal.TryParse(limpo, NumberStyles.Any, CultureInfo.GetCultureInfo("pt-BR"), out var valor) && valor >= 0)
                return Math.Round(valor, 2);
            if (decimal.TryParse(limpo, NumberStyles.Any, CultureInfo.InvariantCulture, out var valorInv) && valorInv >= 0)
                return Math.Round(valorInv, 2);
            return null;
        }

        private static string? LimparOpcional(string? valor, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(valor)) return null;
            var limpo = valor.Trim();
            return limpo.Length > maxLength ? limpo[..maxLength] : limpo;
        }

        private static string FormatarRotuloTipo(string tipo) => tipo switch
        {
            "Prontuario" => "Prontuário",
            "Receita" => "Receita",
            "Exame" => "Exame",
            "Atestado" => "Atestado",
            _ => "Documento"
        };
    }
}
