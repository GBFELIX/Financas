using Acoes_Fiis.Data;
using Acoes_Fiis.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;

namespace Acoes_Fiis.Controllers
{
    public class VeiculoController : Controller
    {
        private readonly Acoes_FiisContext _context;

        public VeiculoController(Acoes_FiisContext context)
        {
            _context = context;
        }

        public IActionResult Index()
        {
            ViewBag.VeiculoAtivo = _context.Veiculos.FirstOrDefault(v => v.Status == StatusVeiculo.Ativo);

            var model = new Veiculo();
            return View(model);
        }

        [HttpPost]
        public IActionResult Index(Veiculo model)
        {
            ViewBag.VeiculoAtivo = _context.Veiculos.FirstOrDefault(v => v.Status == StatusVeiculo.Ativo);

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            model.Parcelas = new List<ParcelaFinanciamento>();
            model.TotalJurosPago = 0;

            decimal saldoDevedor = model.ValorFinanciado;
            decimal taxaDecimal = model.TaxaJurosMensal / 100m;

            if (saldoDevedor <= 0)
            {
                ModelState.AddModelError("", "O valor da entrada não pode ser maior ou igual ao valor do veículo.");
                return View(model);
            }

            // Direciona para a função de cálculo correspondente
            if (model.TipoSistema == SistemaAmortizacao.SAC)
            {
                CalcularSAC(model, saldoDevedor, taxaDecimal);
            }
            else
            {
                CalcularPrice(model, saldoDevedor, taxaDecimal);
            }

            model.ValorTotalPago = model.ValorFinanciado + model.TotalJurosPago;

            return View(model);
        }

        // ==========================================
        // MÉTODOS PRIVADOS DE CÁLCULO
        // ==========================================

        private void CalcularSAC(Veiculo model, decimal saldoDevedor, decimal taxaDecimal)
        {
            decimal amortizacaoConstante = saldoDevedor / model.PrazoMeses;

            for (int i = 1; i <= model.PrazoMeses; i++)
            {
                decimal jurosDoMes = saldoDevedor * taxaDecimal;
                decimal prestacaoDoMes = amortizacaoConstante + jurosDoMes;

                saldoDevedor -= amortizacaoConstante;
                model.TotalJurosPago += jurosDoMes;

                model.Parcelas.Add(new ParcelaFinanciamento
                {
                    Mes = i,
                    Amortizacao = amortizacaoConstante,
                    Juros = jurosDoMes,
                    Prestacao = prestacaoDoMes,
                    SaldoDevedor = Math.Max(0, saldoDevedor)
                });
            }
        }

        private void CalcularPrice(Veiculo model, decimal saldoDevedor, decimal taxaDecimal)
        {
            double i = (double)taxaDecimal;
            double n = model.PrazoMeses;
            double pv = (double)saldoDevedor;

            double prestacaoFixa = pv * ((i * Math.Pow(1 + i, n)) / (Math.Pow(1 + i, n) - 1));
            decimal prestacaoConstante = (decimal)prestacaoFixa;

            for (int mes = 1; mes <= model.PrazoMeses; mes++)
            {
                decimal jurosDoMes = saldoDevedor * taxaDecimal;
                decimal amortizacaoDoMes = prestacaoConstante - jurosDoMes;

                saldoDevedor -= amortizacaoDoMes;
                model.TotalJurosPago += jurosDoMes;

                model.Parcelas.Add(new ParcelaFinanciamento
                {
                    Mes = mes,
                    Amortizacao = amortizacaoDoMes,
                    Juros = jurosDoMes,
                    Prestacao = prestacaoConstante,
                    SaldoDevedor = Math.Max(0, saldoDevedor)
                });
            }
        }
        [HttpPost]
        public IActionResult ConfirmarCompra(Veiculo model)
        {
            model.Status = StatusVeiculo.Ativo;
            model.DataCriacao = DateTime.Now;
            model.DataCompra = DateTime.Now;

            _context.Veiculos.Add(model);
            _context.SaveChanges();

            TempData["Sucesso"] = $"Parabéns! O {model.Modelo} foi adicionado à sua garagem com sucesso.";

            return RedirectToAction(nameof(Dashboard), new { id = model.Id });
        }

        // GET: /Veiculo/Dashboard/5
        public IActionResult Dashboard(int id)
        {
            // O .Include é fundamental para carregar a lista de manutenções atreladas a este veículo
            var veiculo = _context.Veiculos
                .Include(v => v.Manutencoes)
                .FirstOrDefault(v => v.Id == id);

            if (veiculo == null) return NotFound();

            // Recalcula a matemática da aba de finanças
            veiculo.Parcelas = new List<ParcelaFinanciamento>();
            veiculo.TotalJurosPago = 0;
            decimal saldoDevedor = veiculo.ValorFinanciado;
            decimal taxaDecimal = veiculo.TaxaJurosMensal / 100m;

            if (veiculo.TipoSistema == SistemaAmortizacao.SAC)
                CalcularSAC(veiculo, saldoDevedor, taxaDecimal);
            else
                CalcularPrice(veiculo, saldoDevedor, taxaDecimal);

            veiculo.ValorTotalPago = veiculo.ValorFinanciado + veiculo.TotalJurosPago;

            // Ordena as manutenções (Pendentes primeiro, depois por data)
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
        public IActionResult AgendarManutencao(Manutencao model)
        {
            if (!string.IsNullOrEmpty(model.Servico))
            {
                _context.Manutencoes.Add(model);
                _context.SaveChanges();
                TempData["Sucesso"] = "Serviço agendado com sucesso!";
            }
            return RedirectToAction(nameof(Dashboard), new { id = model.VeiculoId });
        }

        [HttpPost]
        public IActionResult ConcluirManutencao(int id, int veiculoId)
        {
            var manutencao = _context.Manutencoes.Find(id);
            if (manutencao != null)
            {
                // 1. Marca a atual como concluída
                manutencao.Realizada = true;

                // 2. REPETIDOR: Verifica se é um serviço que normalmente é anual
                string[] servicosAnuais = { "IPVA", "Seguro", "Licenciamento", "Troca de Óleo" };
                bool deveRepetir = servicosAnuais.Any(s => manutencao.Servico.Contains(s, StringComparison.OrdinalIgnoreCase));

                if (deveRepetir)
                {
                    var novaManutencao = new Manutencao
                    {
                        VeiculoId = veiculoId,
                        Servico = $"{manutencao.Servico}",
                        DataAgendada = manutencao.DataAgendada.AddYears(1), // Joga pra frente 1 ano
                        KmReferencia = manutencao.KmReferencia.HasValue ? manutencao.KmReferencia + 10000 : null, // Soma 10 mil km (se houver)
                        Realizada = false
                    };
                    _context.Manutencoes.Add(novaManutencao);
                    TempData["Sucesso"] = "Manutenção concluída! Já deixamos o próximo agendado para o ano que vem.";
                }
                else
                {
                    TempData["Sucesso"] = "Manutenção marcada como concluída!";
                }

                _context.SaveChanges();
            }
            return RedirectToAction(nameof(Dashboard), new { id = veiculoId });
        }

        [HttpPost]
        public IActionResult ExcluirManutencao(int id, int veiculoId)
        {
            var manutencao = _context.Manutencoes.Find(id);
            if (manutencao != null)
            {
                _context.Manutencoes.Remove(manutencao);
                _context.SaveChanges();
                TempData["Sucesso"] = "Agendamento excluído.";
            }
            return RedirectToAction(nameof(Dashboard), new { id = veiculoId });
        }
        public async Task<IActionResult> Excluir(int? id, string visao)
        {
            if (string.IsNullOrEmpty(visao)) visao = "Gabriel";
            ViewBag.VisaoAtual = visao;

            var carro = _context.Veiculos.Find(id);
            if (carro != null)
            {
                _context.Veiculos.Remove(carro);
                _context.SaveChanges();
                TempData["Sucesso"] = "Veiculo excluído.";
            }

            if (id == null) return NotFound();

            return View("Index");
        }
    }
}