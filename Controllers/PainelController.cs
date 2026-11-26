using Acoes_Fiis.Services;
using Microsoft.AspNetCore.Mvc;
using System.Linq;
using System.Threading.Tasks;

namespace Acoes_Fiis.Controllers
{
    public class PainelController : Controller
    {
        private static readonly string[] VisoesValidas = { "Gabriel", "Ela", "Casal" };

        private readonly PainelService _painel;

        public PainelController(PainelService painel)
        {
            _painel = painel;
        }

        public async Task<IActionResult> Index(string visao)
        {
            visao = VisoesValidas.Contains(visao) ? visao : "Gabriel";
            ViewBag.VisaoAtual = visao;
            return View(await _painel.MontarAsync(visao));
        }
    }
}
