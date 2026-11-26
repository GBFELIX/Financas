using Acoes_Fiis.Data;
using Acoes_Fiis.Models;
using Acoes_Fiis.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Acoes_Fiis.Controllers
{
    public class PricesController : Controller
    {
        private readonly Acoes_FiisContext _context;
        private readonly FinanciamentoService _service;

        public PricesController(Acoes_FiisContext context, FinanciamentoService service)
        {
            _context = context;
            _service = service;
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AdicionarAporte(int priceId, int mes, decimal valor)
        {
            var financiamento = await _context.Financiamentos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == priceId);
            if (financiamento == null) return NotFound();

            if (valor <= 0 || mes < 1 || mes > financiamento.PrazoMeses)
            {
                TempData["Error"] = $"Informe um valor maior que zero e um mês entre 1 e {financiamento.PrazoMeses}.";
                return RedirectToAction(nameof(Details), new { id = priceId });
            }

            var aporte = new AporteExtra
            {
                PriceId = priceId,
                MesReferencia = mes,
                Valor = valor
            };

            _context.AporteExtras.Add(aporte);
            await _context.SaveChangesAsync();
            TempData["Success"] = $"Aporte de {valor:C2} lançado no mês {mes}.";

            // Redireciona de volta para a tela de detalhes para ver o novo cálculo
            return RedirectToAction(nameof(Details), new { id = priceId });
        }
        // GET: Prices
        public async Task<IActionResult> Index(string visao)
        {
            // 1. Mantém o perfil padrão e joga na ViewBag para o Layout funcionar
            if (string.IsNullOrEmpty(visao)) visao = "Gabriel";
            ViewBag.VisaoAtual = visao;

            // 2. Prepara a query em modo IQueryable
            var query = _context.Financiamentos.AsQueryable();

            // 3. Aplica o isolamento por Dono
            if (visao == "Gabriel")
            {
                query = query.Where(x => x.Dono == "Gabriel" || x.Dono == "Casal");
            }
            else if (visao == "Ela")
            {
                query = query.Where(x => x.Dono == "Ela" || x.Dono == "Casal");
            }
            // No modo "Casal" traz todos os financiamentos cadastrados sem filtro

            // 4. Executa a busca (com os aportes, para calcular o resumo de cada cenário)
            var listaFinanciamentos = await query.Include(p => p.AportesPontuais).ToListAsync();

            ViewBag.Resumos = listaFinanciamentos.ToDictionary(p => p.Id, p => _service.Resumir(p));

            return View(listaFinanciamentos);
        }

        // GET: Prices/Details/5
        public async Task<IActionResult> Details(int? id, string visao)
        {
            if (id == null) return NotFound();
            ViewBag.VisaoAtual = string.IsNullOrEmpty(visao) ? "Gabriel" : visao;

            var price = await _context.Financiamentos
                .Include(p => p.AportesPontuais) // Essencial para carregar os aportes do SQL
                .FirstOrDefaultAsync(m => m.Id == id);

            if (price == null) return NotFound();

            // Projeção + resumo (situação de hoje, juros totais e economia com os aportes extras)
            var resumo = _service.Resumir(price);
            price.Projecao = resumo.Projecao;
            ViewBag.Resumo = resumo;

            return View(price);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoverAporte(int aporteId, int priceId)
        {
            var aporte = await _context.AporteExtras.FindAsync(aporteId);
            if (aporte != null)
            {
                _context.AporteExtras.Remove(aporte);
                await _context.SaveChangesAsync();
                TempData["Success"] = "Aporte removido.";
            }
            return RedirectToAction(nameof(Details), new { id = priceId });
        }

        // GET: Prices/Create
        public IActionResult Create(string visao)
        {
            ViewBag.VisaoAtual = string.IsNullOrEmpty(visao) ? "Gabriel" : visao;
            return View();
        }

        // POST: Prices/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Price price, string visao)
        {
            // Remove a propriedade de relacionamento da validação automática para não travar o salvamento
            ModelState.Remove("AportesPontuais");
            ValidarContrato(price);

            if (ModelState.IsValid)
            {
                // Se a sua model exige um Dono e o formulário não enviou, injeta o filtro ativo da tela
                if (string.IsNullOrEmpty(price.Dono))
                {
                    price.Dono = visao == "Casal" ? "Casal" : visao;
                }

                _context.Add(price);
                await _context.SaveChangesAsync();

                return RedirectToAction(nameof(Index), new { visao = visao });
            }

            ViewBag.VisaoAtual = string.IsNullOrEmpty(visao) ? "Gabriel" : visao;
            return View(price);
        }

        // GET: Prices/Edit/5
        public async Task<IActionResult> Edit(int? id, string visao)
        {
            if (id == null) return NotFound();

            var price = await _context.Financiamentos
                .Include(p => p.AportesPontuais)
                .FirstOrDefaultAsync(m => m.Id == id);

            if (price == null) return NotFound();

            ViewBag.VisaoAtual = string.IsNullOrEmpty(visao) ? "Gabriel" : visao;
            return View(price);
        }

        // POST: Prices/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, Price price, string visao)
        {
            if (id != price.Id)
            {
                return NotFound();
            }

            // Remove a propriedade de relacionamento da validação automática na edição também
            ModelState.Remove("AportesPontuais");
            ModelState.Remove("Dono");
            ValidarContrato(price);

            var existente = await _context.Financiamentos
                .Include(p => p.AportesPontuais)
                .FirstOrDefaultAsync(p => p.Id == id);
            if (existente == null) return NotFound();

            if (ModelState.IsValid)
            {
                // Atualiza só os campos do contrato. O Dono NÃO é sobrescrito: antes, editar um financiamento
                // do "Casal" dentro da visão Gabriel passava ele para o Gabriel.
                existente.ValorImovel = price.ValorImovel;
                existente.ValorEntrada = price.ValorEntrada;
                existente.TaxaJurosAnual = price.TaxaJurosAnual;
                existente.PrazoMeses = price.PrazoMeses;
                existente.DataInicio = price.DataInicio;
                existente.AporteExtraMensal = price.AporteExtraMensal;
                existente.ValorPrestação = price.ValorPrestação;

                await _context.SaveChangesAsync();
                TempData["Success"] = "Financiamento atualizado.";
                return RedirectToAction(nameof(Details), new { id = existente.Id, visao = visao });
            }

            price.AportesPontuais = existente.AportesPontuais;
            ViewBag.VisaoAtual = string.IsNullOrEmpty(visao) ? "Gabriel" : visao;
            return View(price);
        }

        // GET: Prices/Delete/5
        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var price = await _context.Financiamentos
                .FirstOrDefaultAsync(m => m.Id == id);
            if (price == null)
            {
                return NotFound();
            }

            return View(price);
        }

        // POST: Prices/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id, string visao)
        {
            var price = await _context.Financiamentos.FindAsync(id);
            if (price != null)
            {
                _context.Financiamentos.Remove(price);
                await _context.SaveChangesAsync();
                TempData["Success"] = "Financiamento excluído.";
            }

            return RedirectToAction(nameof(Index), new { visao });
        }

        // Evita dados que quebram o cálculo (prazo 0, entrada maior que o imóvel etc.)
        private void ValidarContrato(Price p)
        {
            if (p.ValorImovel <= 0) ModelState.AddModelError(nameof(p.ValorImovel), "Informe o valor do imóvel.");
            if (p.ValorEntrada < 0 || p.ValorEntrada >= p.ValorImovel) ModelState.AddModelError(nameof(p.ValorEntrada), "A entrada deve ser menor que o valor do imóvel.");
            if (p.TaxaJurosAnual < 0 || p.TaxaJurosAnual > 100) ModelState.AddModelError(nameof(p.TaxaJurosAnual), "Informe uma taxa anual entre 0 e 100%.");
            if (p.PrazoMeses < 1 || p.PrazoMeses > 480) ModelState.AddModelError(nameof(p.PrazoMeses), "O prazo deve ficar entre 1 e 480 meses.");
            if (p.AporteExtraMensal < 0) ModelState.AddModelError(nameof(p.AporteExtraMensal), "O aporte extra não pode ser negativo.");
        }
    }
}
