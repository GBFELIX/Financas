using Acoes_Fiis.Data;
using Acoes_Fiis.Models;
using Acoes_Fiis.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Diagnostics;

namespace Acoes_Fiis.Controllers
{
    public class AlertaHome
    {
        public string Icone { get; set; } = "bi-info-circle";
        public string Cor { get; set; } = "secondary"; // danger | warning | info
        public string Texto { get; set; } = string.Empty;
        public string Controller { get; set; } = "Financeiros";
        public string Acao { get; set; } = "Index";
        public int? Mes { get; set; }
        public int? Ano { get; set; }
    }

    public class HomeViewModel
    {
        public PainelViewModel Painel { get; set; } = new();
        public List<AlertaHome> Alertas { get; set; } = new();
    }

    public class HomeController : Controller
    {
        private static readonly string[] VisoesValidas = { "Gabriel", "Ela", "Casal" };

        private readonly ILogger<HomeController> _logger;
        private readonly PainelService _painel;
        private readonly Acoes_FiisContext _context;

        public HomeController(ILogger<HomeController> logger, PainelService painel, Acoes_FiisContext context)
        {
            _logger = logger;
            _painel = painel;
            _context = context;
        }

        // GET: Home/Index
        public async Task<IActionResult> Index(string visao)
        {
            visao = VisoesValidas.Contains(visao) ? visao : "Gabriel";
            ViewBag.VisaoAtual = visao;

            var vm = new HomeViewModel { Painel = await _painel.MontarAsync(visao) };
            var p = vm.Painel;
            var pt = PlanejamentoFinanceiro.PtBr;

            foreach (var v in p.Vencimentos.Where(v => v.Atrasado || v.Dias <= 3).Take(4))
            {
                string quando = v.Atrasado ? $"atrasada há {-v.Dias} dia(s)" : v.Dias == 0 ? "vence hoje" : v.Dias == 1 ? "vence amanhã" : $"vence em {v.Dias} dias";
                vm.Alertas.Add(new AlertaHome
                {
                    Icone = v.Tipo == "Fatura" ? "bi-credit-card-2-front" : "bi-receipt",
                    Cor = v.Atrasado ? "danger" : "warning",
                    Texto = $"{v.Descricao}: {v.Valor.ToString("C2", pt)} {quando}"
                });
            }

            foreach (var o in p.Orcamentos.Where(o => o.Percentual >= 80))
            {
                vm.Alertas.Add(new AlertaHome
                {
                    Icone = "bi-bullseye",
                    Cor = o.Percentual >= 100 ? "danger" : "warning",
                    Texto = o.Percentual >= 100
                        ? $"{o.Categoria} estourou o teto em {(-o.Restante).ToString("C2", pt)}"
                        : $"{o.Categoria} já usou {o.Percentual:0}% do teto (sobram {o.Restante.ToString("C2", pt)})"
                });
            }

            foreach (var v in p.Variacoes.Where(v => v.Acima).Take(2))
            {
                vm.Alertas.Add(new AlertaHome
                {
                    Icone = "bi-graph-up-arrow",
                    Cor = "warning",
                    Texto = $"{v.Categoria} está {v.Percentual:0}% acima da média dos últimos 3 meses ({v.Atual.ToString("C0", pt)} contra {v.Media.ToString("C0", pt)})"
                });
            }

            if (DateTime.Today.Day <= 7)
            {
                var anterior = DateTime.Today.AddMonths(-1);
                vm.Alertas.Add(new AlertaHome
                {
                    Icone = "bi-clipboard-check",
                    Cor = "info",
                    Texto = $"O fechamento de {pt.DateTimeFormat.GetMonthName(anterior.Month)} já está pronto: veja quanto sobrou e onde o dinheiro foi",
                    Acao = "Fechamento",
                    Mes = anterior.Month,
                    Ano = anterior.Year
                });
            }

            if (p.Caixa < 0)
                vm.Alertas.Add(new AlertaHome { Icone = "bi-exclamation-octagon", Cor = "danger", Texto = $"Saldo em conta negativo: {p.Caixa.ToString("C2", pt)}" });

            if (p.CustoMensal > 0 && p.MesesReserva < 3)
                vm.Alertas.Add(new AlertaHome { Icone = "bi-shield-exclamation", Cor = "warning", Texto = $"Reserva de emergência cobre só {p.MesesReserva:0.#} mês(es) de custo de vida", Controller = "Carteiras" });

            foreach (var c in p.Cartoes.Where(c => !c.Cartao.DiaFechamento.HasValue || !c.Cartao.DiaVencimento.HasValue))
                vm.Alertas.Add(new AlertaHome { Icone = "bi-credit-card", Cor = "info", Texto = $"Informe fechamento e vencimento do cartão {c.Cartao.Nome} para acompanhar a fatura" });

            try
            {
                var limite = DateTime.Today.AddDays(30);
                var manutencoes = await _context.Manutencoes.AsNoTracking()
                    .Where(m => !m.Realizada && m.DataAgendada <= limite)
                    .OrderBy(m => m.DataAgendada).Take(3).ToListAsync();
                foreach (var m in manutencoes)
                {
                    bool atrasada = m.DataAgendada.Date < DateTime.Today;
                    vm.Alertas.Add(new AlertaHome
                    {
                        Icone = "bi-car-front",
                        Cor = atrasada ? "danger" : "info",
                        Texto = $"Manutenção do veículo: {m.Servico} ({m.DataAgendada:dd/MM}{(atrasada ? ", atrasada" : "")})",
                        Controller = "Veiculo"
                    });
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Falha ao carregar manutenções para a Home");
            }

            return View(vm);
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
