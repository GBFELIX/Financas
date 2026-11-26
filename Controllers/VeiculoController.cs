using Acoes_Fiis.Data;
using Acoes_Fiis.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Acoes_Fiis.Controllers
{
    public class VeiculoController : Controller
    {
        // Serviços que se repetem todo ano ao serem concluídos
        private static readonly string[] ServicosAnuais = { "IPVA", "Seguro", "Licenciamento", "Troca de Óleo" };

        private readonly Acoes_FiisContext _context;

        public VeiculoController(Acoes_FiisContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index()
        {
            await CarregarVeiculoAtivoAsync();
            return View(new Veiculo());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Index(Veiculo model)
        {
            await CarregarVeiculoAtivoAsync();

            if (!ModelState.IsValid) return View(model);

            if (model.ValorFinanciado <= 0)
            {
                ModelState.AddModelError("", "O valor da entrada não pode ser maior ou igual ao valor do veículo.");
                return View(model);
            }

            CalcularCronograma(model);
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ConfirmarCompra(Veiculo model)
        {
            // Não confia no que veio do formulário além dos campos da simulação
            if (!ModelState.IsValid || model.ValorFinanciado <= 0)
            {
                TempData["Error"] = "Não foi possível adicionar o veículo: revise os dados da simulação.";
                return RedirectToAction(nameof(Index));
            }

            var novo = new Veiculo
            {
                Modelo = model.Modelo.Trim(),
                ValorVeiculo = model.ValorVeiculo,
                ValorEntrada = model.ValorEntrada,
                TaxaJurosMensal = model.TaxaJurosMensal,
                PrazoMeses = model.PrazoMeses,
                TipoSistema = model.TipoSistema,
                Status = StatusVeiculo.Ativo,
                DataCriacao = DateTime.Now,
                DataCompra = DateTime.Now
            };

            _context.Veiculos.Add(novo);
            await _context.SaveChangesAsync();

            TempData["Success"] = $"Parabéns! O {novo.Modelo} foi adicionado à sua garagem com sucesso.";
            return RedirectToAction(nameof(Dashboard), new { id = novo.Id });
        }

        // GET: /Veiculo/Dashboard/5
        public async Task<IActionResult> Dashboard(int id)
        {
            var veiculo = await _context.Veiculos
                .Include(v => v.Manutencoes)
                .FirstOrDefaultAsync(v => v.Id == id);

            if (veiculo == null) return NotFound();

            CalcularCronograma(veiculo);

            // Quanto do financiamento já foi pago, contando 1 parcela por mês desde a compra
            int pagas = 0;
            if (veiculo.DataCompra.HasValue)
            {
                var hoje = DateTime.Today;
                var compra = veiculo.DataCompra.Value;
                pagas = (hoje.Year - compra.Year) * 12 + hoje.Month - compra.Month;
                if (hoje.Day < compra.Day) pagas--;
                pagas = Math.Clamp(pagas, 0, veiculo.Parcelas.Count);
            }

            ViewBag.ParcelasPagas = pagas;
            ViewBag.SaldoAtual = pagas == 0
                ? veiculo.ValorFinanciado
                : veiculo.Parcelas[pagas - 1].SaldoDevedor;
            ViewBag.TotalPagoAteAgora = veiculo.Parcelas.Take(pagas).Sum(p => p.Prestacao) + veiculo.ValorEntrada;
            ViewBag.ProximaParcela = pagas < veiculo.Parcelas.Count ? veiculo.Parcelas[pagas] : null;

            // Pendentes primeiro (atrasadas no topo), depois as concluídas
            veiculo.Manutencoes = veiculo.Manutencoes
                .OrderBy(m => m.Realizada)
                .ThenBy(m => m.DataAgendada)
                .ToList();

            return View(veiculo);
        }

        // ==========================================
        // AÇÕES DE MANUTENÇÃO (AGENDA)
        // ==========================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AgendarManutencao(Manutencao model)
        {
            if (string.IsNullOrWhiteSpace(model.Servico) || !await _context.Veiculos.AnyAsync(v => v.Id == model.VeiculoId))
            {
                TempData["Error"] = "Informe o serviço a ser agendado.";
                return RedirectToAction(nameof(Dashboard), new { id = model.VeiculoId });
            }

            model.Id = 0;
            model.Servico = model.Servico.Trim();
            model.Realizada = false;

            _context.Manutencoes.Add(model);
            await _context.SaveChangesAsync();

            TempData["Success"] = "Serviço agendado com sucesso!";
            return RedirectToAction(nameof(Dashboard), new { id = model.VeiculoId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ConcluirManutencao(int id)
        {
            var manutencao = await _context.Manutencoes.FindAsync(id);
            if (manutencao == null) return NotFound();

            int veiculoId = manutencao.VeiculoId;

            // Evita duplicar o agendamento anual se o botão for clicado duas vezes
            if (manutencao.Realizada) return RedirectToAction(nameof(Dashboard), new { id = veiculoId });

            manutencao.Realizada = true;

            bool deveRepetir = ServicosAnuais.Any(s => manutencao.Servico.Contains(s, StringComparison.OrdinalIgnoreCase));
            if (deveRepetir)
            {
                _context.Manutencoes.Add(new Manutencao
                {
                    VeiculoId = veiculoId,
                    Servico = manutencao.Servico,
                    DataAgendada = manutencao.DataAgendada.AddYears(1),
                    KmReferencia = manutencao.KmReferencia + 10000, // null continua null
                    CustoEstimado = manutencao.CustoEstimado,
                    Realizada = false
                });
                TempData["Success"] = "Manutenção concluída! Já deixamos o próximo agendado para o ano que vem.";
            }
            else
            {
                TempData["Success"] = "Manutenção marcada como concluída!";
            }

            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(Dashboard), new { id = veiculoId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ExcluirManutencao(int id)
        {
            var manutencao = await _context.Manutencoes.FindAsync(id);
            if (manutencao == null) return NotFound();

            int veiculoId = manutencao.VeiculoId;
            _context.Manutencoes.Remove(manutencao);
            await _context.SaveChangesAsync();

            TempData["Success"] = "Agendamento excluído.";
            return RedirectToAction(nameof(Dashboard), new { id = veiculoId });
        }

        // Excluir mudava dados via GET (qualquer link/prefetch apagava o carro) e ainda retornava a view sem modelo.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Excluir(int id)
        {
            var carro = await _context.Veiculos.Include(v => v.Manutencoes).FirstOrDefaultAsync(v => v.Id == id);
            if (carro == null) return NotFound();

            _context.Manutencoes.RemoveRange(carro.Manutencoes);
            _context.Veiculos.Remove(carro);
            await _context.SaveChangesAsync();

            TempData["Success"] = "Veículo excluído.";
            return RedirectToAction(nameof(Index));
        }

        // ==========================================
        // MÉTODOS PRIVADOS
        // ==========================================

        private async Task CarregarVeiculoAtivoAsync()
        {
            ViewBag.VeiculoAtivo = await _context.Veiculos
                .AsNoTracking()
                .FirstOrDefaultAsync(v => v.Status == StatusVeiculo.Ativo);
        }

        // Monta a tabela de amortização e os totais (valores arredondados em centavos)
        private static void CalcularCronograma(Veiculo model)
        {
            model.Parcelas = new List<ParcelaFinanciamento>();
            model.TotalJurosPago = 0;

            decimal saldo = model.ValorFinanciado;
            decimal taxa = model.TaxaJurosMensal / 100m;

            if (saldo > 0 && model.PrazoMeses > 0)
            {
                if (model.TipoSistema == SistemaAmortizacao.SAC) CalcularSAC(model, saldo, taxa);
                else CalcularPrice(model, saldo, taxa);
            }

            model.ValorTotalPago = model.ValorFinanciado + model.TotalJurosPago;
        }

        private static void CalcularSAC(Veiculo model, decimal saldo, decimal taxa)
        {
            decimal amortizacao = Math.Round(saldo / model.PrazoMeses, 2);

            for (int mes = 1; mes <= model.PrazoMeses; mes++)
            {
                decimal juros = Math.Round(saldo * taxa, 2);
                // Última parcela quita o resíduo de arredondamento
                decimal amortDoMes = mes == model.PrazoMeses ? saldo : amortizacao;

                saldo -= amortDoMes;
                model.TotalJurosPago += juros;

                model.Parcelas.Add(new ParcelaFinanciamento
                {
                    Mes = mes,
                    Amortizacao = amortDoMes,
                    Juros = juros,
                    Prestacao = amortDoMes + juros,
                    SaldoDevedor = Math.Max(0, saldo)
                });
            }
        }

        private static void CalcularPrice(Veiculo model, decimal saldo, decimal taxa)
        {
            int n = model.PrazoMeses;

            decimal prestacao;
            if (taxa == 0)
            {
                prestacao = Math.Round(saldo / n, 2);
            }
            else
            {
                double i = (double)taxa;
                double fator = Math.Pow(1 + i, n);
                prestacao = Math.Round((decimal)((double)saldo * (i * fator) / (fator - 1)), 2);
            }

            for (int mes = 1; mes <= n; mes++)
            {
                decimal juros = Math.Round(saldo * taxa, 2);
                // Última parcela quita exatamente o saldo restante
                decimal amortDoMes = mes == n ? saldo : prestacao - juros;

                saldo -= amortDoMes;
                model.TotalJurosPago += juros;

                model.Parcelas.Add(new ParcelaFinanciamento
                {
                    Mes = mes,
                    Amortizacao = amortDoMes,
                    Juros = juros,
                    Prestacao = amortDoMes + juros,
                    SaldoDevedor = Math.Max(0, saldo)
                });
            }
        }
    }
}
