using System.Threading;
using System.Threading.Tasks;
using Acoes_Fiis.DTOs.Saude;
using Acoes_Fiis.Services;
using Microsoft.AspNetCore.Mvc;

namespace Acoes_Fiis.Controllers
{
    public class SaudeController : Controller
    {
        private readonly SaudeService _saudeService;

        public SaudeController(SaudeService saudeService)
        {
            _saudeService = saudeService;
        }

        public async Task<IActionResult> Index(string? visao, string? aba, CancellationToken ct)
        {
            var vm = await _saudeService.MontarPainelAsync(visao, ct);
            ViewBag.VisaoAtual = vm.VisaoAtual;
            ViewBag.AbaAtiva = string.IsNullOrWhiteSpace(aba) ? (TempData["AbaSaude"] as string ?? "futuras") : aba;
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SalvarConsulta(SalvarConsultaDto dto, CancellationToken ct)
        {
            string visao = SaudeService.NormalizarVisao(dto.Visao);
            var resultado = await _saudeService.SalvarConsultaAsync(dto, ct);
            AplicarFeedback(resultado);
            return RedirectToAction(nameof(Index), new { visao });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ConcluirConsulta(ConcluirConsultaDto dto, CancellationToken ct)
        {
            string visao = SaudeService.NormalizarVisao(dto.Visao);
            var resultado = await _saudeService.ConcluirConsultaAsync(dto, ct);
            AplicarFeedback(resultado);
            return RedirectToAction(nameof(Index), new { visao });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ExcluirConsulta(int id, string? visao, CancellationToken ct)
        {
            visao = SaudeService.NormalizarVisao(visao);
            var resultado = await _saudeService.ExcluirConsultaAsync(id, ct);
            AplicarFeedback(resultado);
            return RedirectToAction(nameof(Index), new { visao });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(SaudeService.TamanhoMaximoArquivoBytes + 1024 * 1024)]
        public async Task<IActionResult> SalvarDocumento(SalvarDocumentoSaudeDto dto, CancellationToken ct)
        {
            string visao = SaudeService.NormalizarVisao(dto.Visao);
            var resultado = await _saudeService.SalvarDocumentoAsync(dto, ct);
            AplicarFeedback(resultado);
            return RedirectToAction(nameof(Index), new { visao });
        }

        [HttpGet]
        public async Task<IActionResult> AbrirDocumento(int id, bool download = false, CancellationToken ct = default)
        {
            var arquivo = await _saudeService.ObterArquivoDocumentoAsync(id, ct);
            if (arquivo == null)
            {
                return NotFound("Arquivo não encontrado.");
            }

            if (download)
            {
                return PhysicalFile(arquivo.CaminhoFisico, arquivo.ContentType, arquivo.NomeDownload);
            }

            Response.Headers["Content-Disposition"] = $"inline; filename=\"{arquivo.NomeDownload.Replace("\"", "")}\"";
            return PhysicalFile(arquivo.CaminhoFisico, arquivo.ContentType);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ExcluirDocumento(int id, string? visao, CancellationToken ct)
        {
            visao = SaudeService.NormalizarVisao(visao);
            var resultado = await _saudeService.ExcluirDocumentoAsync(id, ct);
            AplicarFeedback(resultado);
            return RedirectToAction(nameof(Index), new { visao });
        }

        private void AplicarFeedback(ResultadoSaudeDto resultado)
        {
            TempData["AbaSaude"] = resultado.AbaDestino;
            TempData[resultado.Sucesso ? "Success" : "Error"] = resultado.Mensagem;
        }
    }
}
