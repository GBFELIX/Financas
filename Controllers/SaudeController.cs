using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Acoes_Fiis.Data;
using Acoes_Fiis.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Acoes_Fiis.Controllers
{
    public class SaudeController : Controller
    {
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

        private const long TamanhoMaximoArquivoBytes = 15 * 1024 * 1024; // 15 MB

        private readonly Acoes_FiisContext _context;
        private readonly IWebHostEnvironment _env;

        public SaudeController(Acoes_FiisContext context, IWebHostEnvironment env)
        {
            _context = context;
            _env = env;
        }

        private static string NormalizarVisao(string? visao)
        {
            return !string.IsNullOrWhiteSpace(visao) && VisoesValidas.Contains(visao) ? visao : "Gabriel";
        }

        private static string NormalizarStatus(string? status)
        {
            return !string.IsNullOrWhiteSpace(status) && StatusValidos.Contains(status) ? status : "Agendada";
        }

        private static string NormalizarTipoDocumento(string? tipo)
        {
            return !string.IsNullOrWhiteSpace(tipo) && TiposDocumentoValidos.Contains(tipo) ? tipo : "Prontuario";
        }

        private static decimal? ParseDecimalOpcionalBR(string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto)) return null;
            var limpo = texto.Replace("R$", "").Trim();
            if (decimal.TryParse(limpo, NumberStyles.Any, CultureInfo.GetCultureInfo("pt-BR"), out var valor) && valor >= 0)
            {
                return Math.Round(valor, 2);
            }
            if (decimal.TryParse(limpo, NumberStyles.Any, CultureInfo.InvariantCulture, out var valorInv) && valorInv >= 0)
            {
                return Math.Round(valorInv, 2);
            }
            return null;
        }

        public async Task<IActionResult> Index(string? visao, string? aba)
        {
            visao = NormalizarVisao(visao);
            ViewBag.VisaoAtual = visao;
            ViewBag.AbaAtiva = string.IsNullOrWhiteSpace(aba) ? (TempData["AbaSaude"] as string ?? "futuras") : aba;

            var queryConsultas = _context.ConsultasMedicas
                .AsNoTracking()
                .Include(c => c.Documentos)
                .AsQueryable();

            var queryDocumentos = _context.DocumentosSaude
                .AsNoTracking()
                .Include(d => d.ConsultaMedica)
                .AsQueryable();

            if (visao != "Casal")
            {
                queryConsultas = queryConsultas.Where(c => c.Dono == visao || c.Dono == "Casal");
                queryDocumentos = queryDocumentos.Where(d => d.Dono == visao || d.Dono == "Casal");
            }

            var todasConsultas = await queryConsultas
                .OrderByDescending(c => c.DataHora)
                .ToListAsync();

            var documentos = await queryDocumentos
                .OrderByDescending(d => d.DataDocumento)
                .ThenByDescending(d => d.Id)
                .ToListAsync();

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

            var vm = new SaudeViewModel
            {
                VisaoAtual = visao,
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

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SalvarConsulta(
            int? id,
            string especialidade,
            string? medico,
            string? local,
            DateTime dataHora,
            string status,
            string? motivo,
            string? diagnostico,
            string? observacoes,
            string? valor,
            string? dono,
            string? visao)
        {
            visao = NormalizarVisao(visao);
            especialidade = (especialidade ?? string.Empty).Trim();

            if (string.IsNullOrWhiteSpace(especialidade) || especialidade.Length > 100)
            {
                TempData["Error"] = "Informe a especialidade da consulta (até 100 caracteres).";
                return RedirectToAction(nameof(Index), new { visao });
            }

            if (dataHora == default)
            {
                dataHora = DateTime.Now;
            }

            string statusNormalizado = NormalizarStatus(status);
            string donoNormalizado = !string.IsNullOrWhiteSpace(dono) && VisoesValidas.Contains(dono) ? dono : visao;

            ConsultaMedica? consulta = id.HasValue && id.Value > 0
                ? await _context.ConsultasMedicas.FirstOrDefaultAsync(c => c.Id == id.Value)
                : null;

            bool ehNovo = consulta == null;
            if (consulta == null)
            {
                consulta = new ConsultaMedica { DataCadastro = DateTime.Now };
                _context.ConsultasMedicas.Add(consulta);
            }

            consulta.Especialidade = especialidade;
            consulta.Medico = LimparOpcional(medico, 120);
            consulta.Local = LimparOpcional(local, 150);
            consulta.DataHora = dataHora;
            consulta.Status = statusNormalizado;
            consulta.Motivo = LimparOpcional(motivo, 250);
            consulta.Diagnostico = LimparOpcional(diagnostico, 1000);
            consulta.Observacoes = LimparOpcional(observacoes, 1000);
            consulta.Valor = ParseDecimalOpcionalBR(valor);
            consulta.Dono = donoNormalizado;

            await _context.SaveChangesAsync();

            TempData["AbaSaude"] = statusNormalizado == "Agendada" ? "futuras" : "ultimas";
            TempData["Success"] = ehNovo
                ? (statusNormalizado == "Agendada"
                    ? $"Consulta de {especialidade} agendada para {dataHora:dd/MM/yyyy HH:mm}."
                    : $"Consulta de {especialidade} registrada no histórico.")
                : $"Consulta de {especialidade} atualizada com sucesso.";

            return RedirectToAction(nameof(Index), new { visao });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ConcluirConsulta(
            int id,
            string? diagnostico,
            string? observacoes,
            string? valor,
            string? visao)
        {
            visao = NormalizarVisao(visao);
            var consulta = await _context.ConsultasMedicas.FirstOrDefaultAsync(c => c.Id == id);
            if (consulta == null)
            {
                TempData["Error"] = "Consulta não encontrada.";
                return RedirectToAction(nameof(Index), new { visao });
            }

            consulta.Status = "Realizada";
            if (!string.IsNullOrWhiteSpace(diagnostico)) consulta.Diagnostico = LimparOpcional(diagnostico, 1000);
            if (!string.IsNullOrWhiteSpace(observacoes)) consulta.Observacoes = LimparOpcional(observacoes, 1000);

            var valorDecimal = ParseDecimalOpcionalBR(valor);
            if (valorDecimal.HasValue) consulta.Valor = valorDecimal;

            await _context.SaveChangesAsync();

            TempData["AbaSaude"] = "ultimas";
            TempData["Success"] = $"Consulta de {consulta.Especialidade} marcada como realizada!";
            return RedirectToAction(nameof(Index), new { visao });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ExcluirConsulta(int id, string? visao)
        {
            visao = NormalizarVisao(visao);
            var consulta = await _context.ConsultasMedicas
                .Include(c => c.Documentos)
                .FirstOrDefaultAsync(c => c.Id == id);

            if (consulta != null)
            {
                // Desvincula explicitamente documentos para funcionar em qualquer provider (SQL Server / SQLite)
                foreach (var doc in consulta.Documentos)
                {
                    doc.ConsultaMedicaId = null;
                }

                _context.ConsultasMedicas.Remove(consulta);
                await _context.SaveChangesAsync();
                TempData["Success"] = $"Consulta de {consulta.Especialidade} excluída. Eventuais prontuários/receitas foram mantidos.";
            }

            return RedirectToAction(nameof(Index), new { visao });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(TamanhoMaximoArquivoBytes + 1024 * 1024)]
        public async Task<IActionResult> SalvarDocumento(
            int? id,
            string tipo,
            string titulo,
            DateTime dataDocumento,
            string? medico,
            string? especialidade,
            string? descricao,
            int? consultaMedicaId,
            string? dono,
            IFormFile? arquivo,
            string? visao)
        {
            visao = NormalizarVisao(visao);
            titulo = (titulo ?? string.Empty).Trim();

            if (string.IsNullOrWhiteSpace(titulo) || titulo.Length > 150)
            {
                TempData["Error"] = "Informe um título válido para o documento (até 150 caracteres).";
                TempData["AbaSaude"] = "documentos";
                return RedirectToAction(nameof(Index), new { visao });
            }

            string tipoNormalizado = NormalizarTipoDocumento(tipo);
            string donoNormalizado = !string.IsNullOrWhiteSpace(dono) && VisoesValidas.Contains(dono) ? dono : visao;

            if (dataDocumento == default) dataDocumento = DateTime.Today;

            string? caminhoSalvo = null;
            string? nomeOriginal = null;

            if (arquivo != null && arquivo.Length > 0)
            {
                if (arquivo.Length > TamanhoMaximoArquivoBytes)
                {
                    TempData["Error"] = "O arquivo excede o limite máximo de 15 MB.";
                    TempData["AbaSaude"] = "documentos";
                    return RedirectToAction(nameof(Index), new { visao });
                }

                string ext = Path.GetExtension(arquivo.FileName).ToLowerInvariant();
                if (!ExtensoesPermitidas.ContainsKey(ext) || !await ValidarAssinaturaArquivoAsync(arquivo, ext))
                {
                    TempData["Error"] = "Formato não permitido. Envie PDF, PNG, JPG ou WEBP legítimo.";
                    TempData["AbaSaude"] = "documentos";
                    return RedirectToAction(nameof(Index), new { visao });
                }

                string pastaDestino = Path.Combine(ObterWebRootPath(), "uploads", "saude");
                Directory.CreateDirectory(pastaDestino);

                string prefixo = tipoNormalizado.ToLowerInvariant();
                string nomeArquivo = $"{donoNormalizado.ToLowerInvariant()}_{prefixo}_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N")[..8]}{ext}";
                string caminhoFisico = Path.Combine(pastaDestino, nomeArquivo);

                await using (var fs = new FileStream(caminhoFisico, FileMode.Create, FileAccess.Write, FileShare.None, 8192, useAsync: true))
                {
                    await arquivo.CopyToAsync(fs);
                }

                caminhoSalvo = $"/uploads/saude/{nomeArquivo}";
                nomeOriginal = LimparOpcional(Path.GetFileName(arquivo.FileName), 200);
            }

            if (consultaMedicaId.HasValue && consultaMedicaId.Value > 0)
            {
                bool existeConsulta = await _context.ConsultasMedicas.AnyAsync(c => c.Id == consultaMedicaId.Value);
                if (!existeConsulta) consultaMedicaId = null;
            }
            else
            {
                consultaMedicaId = null;
            }

            DocumentoSaude? doc = id.HasValue && id.Value > 0
                ? await _context.DocumentosSaude.FirstOrDefaultAsync(d => d.Id == id.Value)
                : null;

            bool ehNovo = doc == null;
            if (doc == null)
            {
                doc = new DocumentoSaude { DataCadastro = DateTime.Now };
                _context.DocumentosSaude.Add(doc);
            }

            doc.Tipo = tipoNormalizado;
            doc.Titulo = titulo;
            doc.DataDocumento = dataDocumento.Date;
            doc.Medico = LimparOpcional(medico, 120);
            doc.Especialidade = LimparOpcional(especialidade, 100);
            doc.Descricao = LimparOpcional(descricao, 2000);
            doc.ConsultaMedicaId = consultaMedicaId;
            doc.Dono = donoNormalizado;

            if (caminhoSalvo != null)
            {
                RemoverArquivoFisicoSeguro(doc.PathArquivo);
                doc.PathArquivo = caminhoSalvo;
                doc.NomeArquivoOriginal = nomeOriginal;
            }

            await _context.SaveChangesAsync();

            TempData["AbaSaude"] = "documentos";
            TempData["Success"] = ehNovo
                ? $"{FormatarRotuloTipo(tipoNormalizado)} \"{titulo}\" guardado com sucesso."
                : $"{FormatarRotuloTipo(tipoNormalizado)} \"{titulo}\" atualizado.";

            return RedirectToAction(nameof(Index), new { visao });
        }

        [HttpGet]
        public async Task<IActionResult> AbrirDocumento(int id, bool download = false)
        {
            var doc = await _context.DocumentosSaude.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id);
            if (doc == null || string.IsNullOrWhiteSpace(doc.PathArquivo))
            {
                return NotFound("Arquivo não encontrado.");
            }

            string? caminhoFisico = ResolverCaminhoSeguro(doc.PathArquivo);
            if (caminhoFisico == null || !System.IO.File.Exists(caminhoFisico))
            {
                return NotFound("Arquivo físico não localizado no servidor.");
            }

            string ext = Path.GetExtension(caminhoFisico).ToLowerInvariant();
            string contentType = ExtensoesPermitidas.TryGetValue(ext, out var mime) ? mime : "application/octet-stream";
            string nomeDownload = string.IsNullOrWhiteSpace(doc.NomeArquivoOriginal)
                ? Path.GetFileName(caminhoFisico)
                : doc.NomeArquivoOriginal;

            if (download)
            {
                return PhysicalFile(caminhoFisico, contentType, nomeDownload);
            }

            Response.Headers["Content-Disposition"] = $"inline; filename=\"{nomeDownload.Replace("\"", "")}\"";
            return PhysicalFile(caminhoFisico, contentType);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ExcluirDocumento(int id, string? visao)
        {
            visao = NormalizarVisao(visao);
            var doc = await _context.DocumentosSaude.FirstOrDefaultAsync(d => d.Id == id);
            if (doc != null)
            {
                RemoverArquivoFisicoSeguro(doc.PathArquivo);
                _context.DocumentosSaude.Remove(doc);
                await _context.SaveChangesAsync();
                TempData["Success"] = $"Documento \"{doc.Titulo}\" excluído.";
            }

            TempData["AbaSaude"] = "documentos";
            return RedirectToAction(nameof(Index), new { visao });
        }

        private string ObterWebRootPath()
        {
            if (!string.IsNullOrWhiteSpace(_env.WebRootPath)) return _env.WebRootPath;
            return Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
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
                if (caminho != null && System.IO.File.Exists(caminho))
                {
                    System.IO.File.Delete(caminho);
                }
            }
            catch
            {
                // Ignora erro de remoção física para não bloquear exclusão do registro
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
