using Acoes_Fiis.Data;
using Acoes_Fiis.DTOs.Carteira;
using Acoes_Fiis.DTOs.Pluggy;
using Acoes_Fiis.Models;
using Acoes_Fiis.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;


namespace Acoes_Fiis.Controllers
{
    public class FinanceirosController : Controller
    {
        private readonly Acoes_FiisContext _context;
        private readonly FinanciamentoService _service;
        private readonly IWebHostEnvironment _env;
        private readonly PluggyFinanceiroService _pluggyFinanceiro;

        private const long TamanhoMaxAnexo = 5 * 1024 * 1024;
        private static readonly string[] ExtensoesAnexo = { ".pdf", ".jpg", ".jpeg", ".png", ".webp" };

        private const decimal FatorLiquidoIR = 0.825m;
        private const decimal TaxaCaixinhaAnual = 10.75m;
        private const int MaxParcelas = 120;
        private static readonly string[] VisoesValidas = { "Gabriel", "Ela", "Casal" };

        private static string NormalizarVisao(string visao) => VisoesValidas.Contains(visao) ? visao : "Gabriel";

        public FinanceirosController(
            Acoes_FiisContext context,
            FinanciamentoService service,
            IWebHostEnvironment env,
            PluggyFinanceiroService pluggyFinanceiro)
        {
            _context = context;
            _service = service;
            _env = env;
            _pluggyFinanceiro = pluggyFinanceiro;
        }

        private string PastaAnexos => Path.Combine(_env.ContentRootPath, "App_Data", "anexos");

        /// <summary>Grava o comprovante em App_Data/anexos (fora do wwwroot). Retorna o nome salvo ou o motivo da recusa.</summary>
        private async Task<(string? nome, string? erro)> SalvarAnexoAsync(IFormFile? arquivo)
        {
            if (arquivo == null || arquivo.Length == 0) return (null, null);
            if (arquivo.Length > TamanhoMaxAnexo) return (null, "O comprovante passa de 5 MB.");

            string ext = Path.GetExtension(arquivo.FileName).ToLowerInvariant();
            if (!ExtensoesAnexo.Contains(ext)) return (null, "Comprovante deve ser PDF, JPG, PNG ou WEBP.");

            Directory.CreateDirectory(PastaAnexos);
            string nome = $"{Guid.NewGuid():N}{ext}";
            await using var fs = System.IO.File.Create(Path.Combine(PastaAnexos, nome));
            await arquivo.CopyToAsync(fs);
            return (nome, null);
        }

        /// <summary>Apaga o arquivo se nenhum lançamento restante ainda aponta para ele.</summary>
        private async Task LimparAnexoOrfaoAsync(string? nome)
        {
            if (string.IsNullOrWhiteSpace(nome)) return;
            nome = Path.GetFileName(nome);
            if (await _context.Financeiro.AnyAsync(f => f.Anexo == nome)) return;

            string caminho = Path.Combine(PastaAnexos, nome);
            try { if (System.IO.File.Exists(caminho)) System.IO.File.Delete(caminho); } catch (IOException) { }
        }

        [HttpGet]
        public async Task<IActionResult> Anexo(int id)
        {
            var nome = await _context.Financeiro.AsNoTracking().Where(f => f.Id == id).Select(f => f.Anexo).FirstOrDefaultAsync();
            if (string.IsNullOrWhiteSpace(nome)) return NotFound();

            nome = Path.GetFileName(nome);
            string caminho = Path.Combine(PastaAnexos, nome);
            if (!System.IO.File.Exists(caminho)) return NotFound();

            string tipo = Path.GetExtension(nome).ToLowerInvariant() switch
            {
                ".pdf" => "application/pdf",
                ".png" => "image/png",
                ".webp" => "image/webp",
                _ => "image/jpeg"
            };
            return PhysicalFile(caminho, tipo);
        }

        // GET: Financeiros
        public async Task<IActionResult> Index(int? mes, int? ano, string visao)
        {
            visao = NormalizarVisao(visao);
            ViewBag.VisaoAtual = visao;
            ViewBag.Cartoes = await _context.CartoesCredito.Where(c => c.Ativo).OrderBy(c => c.Nome).Select(c => c.Nome).ToListAsync();

            int filtroMes = mes ?? DateTime.Now.Month;
            int filtroAno = ano ?? DateTime.Now.Year;

            DateTime dozeMesesAtras = DateTime.Now.AddMonths(-12);
            DateTime primeiroDiaMesAtual = new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1);

            // 1. Inicialização de Queries e Filtro de Visão (Dono)
            var (queryFinanceiro, queryContasFixas, queryCarteira) = InicializarQueriesFiltradas(visao);

            // 2. Carregamento Assíncrono de Dados Base
            var financeiroData = await queryFinanceiro.ToListAsync();
            var lancamentos = financeiroData.Where(x => x.Data.Month == filtroMes && x.Data.Year == filtroAno).ToList();
            var contasFixas = await queryContasFixas.ToListAsync();
            var ativosRF = await queryCarteira.Where(x => x.TipoAtivo == "RendaFixa").ToListAsync();

            // 3. Processamento das Médias de Sobra de Perfil (ViewBags)
            ProcessarMediasSobraUsuarios(financeiroData, dozeMesesAtras);

            // 4. Processamento do Financiamento Imobiliário
            var (valorParcelaFinal, totalAmortizadoNoMes) = await ProcessarParcelaFinanciamento(filtroMes, filtroAno, visao);

            // 5. Mapeamento de Status de Pagamento das Contas Fixas e Cálculo do Pendente
            var lancamentosParcela = PlanejamentoFinanceiro.LancamentosDaParcela(lancamentos, valorParcelaFinal);
            bool parcelaPaga = valorParcelaFinal <= 0 || lancamentosParcela.Count > 0;
            var (pendente, pagoContas) = ProcessarStatusContasFixas(contasFixas, lancamentos, valorParcelaFinal, parcelaPaga);

            // 6. Consolidação de Balanços e Cálculos de Rendimento
            decimal totalRendimentoliquido = CalcularRendimentoAtivosRF(ativosRF);
            // "Já pago" = o que quitou as contas fixas + a parcela do financiamento (mesma base do "pendente")
            decimal totalPagoCasa = pagoContas + lancamentosParcela.Sum(l => l.Valor);

            var resumoMensal = GerarResumoMensal(financeiroData);
            decimal entradasMesCorrente = financeiroData.Where(x => x.Data.Month == filtroMes && x.Data.Year == filtroAno && x.Tipo == "Entrada").Sum(x => x.Valor);
            decimal saidasMesCorrente = financeiroData.Where(x => x.Data.Month == filtroMes && x.Data.Year == filtroAno && x.Tipo == "Despesa").Sum(x => x.Valor);

            // 7. Cálculos de Patrimônio Líquido Real
            decimal saldoFinanceiroAteHoje = financeiroData.Where(x => x.Data.Date <= DateTime.Now.Date).Sum(x => x.Tipo == "Entrada" ? x.Valor : -x.Valor);
            decimal rendimentoLiquidoCaixinha = (saldoFinanceiroAteHoje * (TaxaCaixinhaAnual / 12 / 100)) * FatorLiquidoIR;

            decimal totalInvestidoRendaVariavel = await queryCarteira.Where(x => x.TipoAtivo == "Acao" || x.TipoAtivo == "Fii").SumAsync(x => x.Quantidade * x.PrecoMedio);
            decimal totalInvestidoRendaFixa = await queryCarteira.Where(x => x.TipoAtivo == "RendaFixa").SumAsync(x => x.Quantidade * x.PrecoMedio);
            decimal patrimonioTotalReal = totalInvestidoRendaVariavel + totalInvestidoRendaFixa + saldoFinanceiroAteHoje + rendimentoLiquidoCaixinha;

            // 8. Histórico Geral e Construção dos Gráficos de 12 Meses
            decimal mediaSobraHistorica = CalcularMediaSobraHistorica(financeiroData, dozeMesesAtras, primeiroDiaMesAtual);
            GerarDadosGraficos12Meses(financeiroData, totalRendimentoliquido, rendimentoLiquidoCaixinha);

            // 8.1 Orçamento, faturas de cartão e próximos vencimentos
            var hoje = DateTime.Today;
            var tetos = await _context.OrcamentosCategoria.AsNoTracking().Where(o => o.Dono == visao).OrderBy(o => o.Categoria).ToListAsync();
            var cartoesAtivos = await _context.CartoesCredito.AsNoTracking().Where(c => c.Ativo).OrderBy(c => c.Nome).ToListAsync();
            var resumosCartao = cartoesAtivos.Select(c => PlanejamentoFinanceiro.ResumirCartao(c, financeiroData, hoje)).ToList();
            var lancamentosHoje = financeiroData.Where(x => x.Data.Month == hoje.Month && x.Data.Year == hoje.Year).ToList();
            var parcelasFinanciamento = await ObterVencimentosFinanciamento(visao, lancamentosHoje, hoje);
            var vencimentos = PlanejamentoFinanceiro.Vencimentos(contasFixas, lancamentosHoje, resumosCartao, parcelasFinanciamento, hoje);

            // 9. Montagem Final da ViewModel
            var viewModel = new FluxoCaixaViewModel
            {
                Lancamentos = lancamentos,
                MesAtual = filtroMes,
                AnoAtual = filtroAno,
                ContasFixas = contasFixas,
                EntradasRecorrentes = await _context.EntradasRecorrentes
                    .Where(e => visao == "Casal" || e.Dono == visao || e.Dono == "Casal")
                    .OrderBy(e => e.DiaRecebimento).ThenBy(e => e.Descricao).ToListAsync(),
                ValorParcelaAtual = valorParcelaFinal,
                ParcelaPaga = parcelaPaga,
                TotalAmortizacaoMes = totalAmortizadoNoMes,
                TotalPagoCasa = totalPagoCasa,
                TotalPendenteCasa = pendente,
                MediaSobraHistorica = mediaSobraHistorica,
                ResumoMensal = resumoMensal,
                EntradasMesCorrente = entradasMesCorrente,
                SaidasMesCorrente = saidasMesCorrente,
                RendimentoRendaFixaMes = totalRendimentoliquido + rendimentoLiquidoCaixinha,
                PatrimonioTotalReal = patrimonioTotalReal,
                TotalRendaVariavel = totalInvestidoRendaVariavel,
                SaldoEmConta = saldoFinanceiroAteHoje,
                Tetos = tetos,
                Orcamentos = PlanejamentoFinanceiro.Orcamento(lancamentos, tetos),
                Cartoes = resumosCartao,
                Vencimentos = vencimentos,
                Parcelamentos = PlanejamentoFinanceiro.Parcelamentos(financeiroData, hoje),
                ComprometidoMeses = PlanejamentoFinanceiro.ComprometidoPorMes(financeiroData, hoje),
                Variacoes = PlanejamentoFinanceiro.VariacaoCategorias(financeiroData, filtroAno, filtroMes)
            };

            ViewBag.PluggyPronto = _pluggyFinanceiro.EstaProntoParaVisao(visao);
            ViewBag.PluggyAutoCartaoAtivo = _pluggyFinanceiro.AutoCartaoAtivo;
            ViewBag.PluggyIntervaloHorasCartao = _pluggyFinanceiro.IntervaloHorasCartao;
            ViewBag.PluggyUltimaSincCartao = _pluggyFinanceiro.UltimaSincronizacaoCartao;
            ViewBag.PluggyUltimoResumoCartao = _pluggyFinanceiro.UltimoResumoCartao;
            ViewBag.PluggyDataInicioFinanceiro = _pluggyFinanceiro.DataInicioSincronizacaoFinanceiro;
            ViewBag.PluggyMesAtivo = new DateTime(filtroAno, filtroMes, 1) >= _pluggyFinanceiro.DataInicioSincronizacaoFinanceiro;
            return View(viewModel);
        }

        private async Task<List<VencimentoItem>> ObterVencimentosFinanciamento(string visao, List<Financeiro> lancamentosHoje, DateTime hoje)
        {
            var financiamento = await _context.Financiamentos.AsNoTracking().Include(f => f.AportesPontuais).FirstOrDefaultAsync();
            if (financiamento == null) return new List<VencimentoItem>();

            decimal fator = (visao == "Gabriel" || visao == "Ela") ? 0.5m : 1m;
            return PlanejamentoFinanceiro.VencimentosFinanciamento(_service.GerarSimulacao(financiamento), fator, lancamentosHoje, hoje);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SalvarOrcamentos(string[] categorias, string[] limites, int? mes, int? ano, string visao)
        {
            visao = NormalizarVisao(visao);
            categorias ??= Array.Empty<string>();
            limites ??= Array.Empty<string>();

            var existentes = await _context.OrcamentosCategoria.Where(o => o.Dono == visao).ToListAsync();

            for (int i = 0; i < categorias.Length && i < limites.Length; i++)
            {
                string categoria = (categorias[i] ?? string.Empty).Trim();
                if (!PlanejamentoFinanceiro.CategoriasDespesa.Contains(categoria)) continue;

                decimal.TryParse((limites[i] ?? string.Empty).Replace("R$", "").Trim(), System.Globalization.NumberStyles.Any, PlanejamentoFinanceiro.PtBr, out var valor);
                var atual = existentes.FirstOrDefault(o => o.Categoria == categoria);

                if (valor <= 0)
                {
                    if (atual != null) _context.OrcamentosCategoria.Remove(atual);
                }
                else if (atual != null)
                {
                    atual.ValorLimite = valor;
                }
                else
                {
                    _context.OrcamentosCategoria.Add(new OrcamentoCategoria { Categoria = categoria, ValorLimite = valor, Dono = visao });
                }
            }

            await _context.SaveChangesAsync();
            TempData["Casa"] = "Orçamento atualizado.";
            return RedirectToAction(nameof(Index), new { mes, ano, visao });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ConfigurarCartao(int id, int? diaFechamento, int? diaVencimento, string limite, int? mes, int? ano, string visao)
        {
            visao = NormalizarVisao(visao);

            var cartao = await _context.CartoesCredito.FindAsync(id);
            if (cartao == null) return RedirectToAction(nameof(Index), new { mes, ano, visao });

            if ((diaFechamento.HasValue && (diaFechamento < 1 || diaFechamento > 31)) || (diaVencimento.HasValue && (diaVencimento < 1 || diaVencimento > 31)))
            {
                TempData["Erro"] = "Fechamento e vencimento devem ser dias entre 1 e 31.";
                return RedirectToAction(nameof(Index), new { mes, ano, visao });
            }

            decimal? limiteValor = null;
            if (decimal.TryParse((limite ?? string.Empty).Replace("R$", "").Trim(), System.Globalization.NumberStyles.Any, PlanejamentoFinanceiro.PtBr, out var l) && l > 0)
                limiteValor = l;

            cartao.DiaFechamento = diaFechamento;
            cartao.DiaVencimento = diaVencimento;
            cartao.Limite = limiteValor;
            await _context.SaveChangesAsync();

            TempData["Casa"] = $"Cartão {cartao.Nome} atualizado.";
            return RedirectToAction(nameof(Index), new { mes, ano, visao });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> LancarContasPendentes(int mes, int ano, string visao)
        {
            visao = NormalizarVisao(visao);
            if (mes < 1 || mes > 12 || ano < 2000 || ano > 2100)
                return RedirectToAction(nameof(Index), new { visao });

            var (_, queryContasFixas, _) = InicializarQueriesFiltradas(visao);
            var contas = await queryContasFixas.Where(c => c.EhRecorrente).ToListAsync();
            var despesasDoMes = (await _context.Financeiro.Where(f => f.Tipo == "Despesa").ToListAsync())
                .Where(f => f.Data.Month == mes && f.Data.Year == ano).ToList();

            int criados = 0;
            foreach (var conta in contas.Where(c => !string.IsNullOrWhiteSpace(c.Descricao) && c.Valor > 0))
            {
                if (PlanejamentoFinanceiro.ContaPaga(conta, despesasDoMes)) continue;

                int dia = Math.Clamp(conta.DiaVencimento ?? 1, 1, DateTime.DaysInMonth(ano, mes));
                _context.Financeiro.Add(new Financeiro
                {
                    Data = new DateTime(ano, mes, dia),
                    Descricao = conta.Descricao,
                    Valor = conta.Valor,
                    Tipo = "Despesa",
                    Categoria = conta.Categoria,
                    Pagamento = "Débito",
                    Dono = conta.Dono,
                    ContaFixaId = conta.Id
                });
                criados++;
            }

            if (criados > 0) await _context.SaveChangesAsync();

            TempData["Casa"] = criados > 0
                ? $"{criados} conta(s) fixa(s) lançada(s) em {mes:D2}/{ano}."
                : "Não havia contas fixas pendentes neste mês.";
            return RedirectToAction(nameof(Index), new { mes, ano, visao });
        }

        private (IQueryable<Financeiro>, IQueryable<ContaFixa>, IQueryable<Carteira>) InicializarQueriesFiltradas(string visao)
        {
            var queryFinanceiro = _context.Financeiro.AsQueryable();
            var queryContasFixas = _context.ContasFixas.AsQueryable();
            var queryCarteira = _context.Carteira.AsQueryable();

            if (visao == "Gabriel" || visao == "Ela")
            {
                string donoAlvo = visao == "Gabriel" ? "Gabriel" : "Ela";
                queryFinanceiro = queryFinanceiro.Where(x => x.Dono == donoAlvo || x.Dono == "Casal");
                queryContasFixas = queryContasFixas.Where(x => x.Dono == donoAlvo || x.Dono == "Casal");
                queryCarteira = queryCarteira.Where(x => x.Dono == donoAlvo || x.Dono == "Casal");
            }

            return (queryFinanceiro, queryContasFixas, queryCarteira);
        }

        private void ProcessarMediasSobraUsuarios(List<Financeiro> financeiroData, DateTime dozeMesesAtras)
        {
            var agrupadoGabriel = financeiroData
                .Where(f => f.Dono == "Gabriel" && f.Data >= dozeMesesAtras)
                .GroupBy(f => new { f.Data.Year, f.Data.Month })
                .Select(g => g.Where(x => x.Tipo == "Entrada").Sum(x => x.Valor) - g.Where(x => x.Tipo == "Despesa").Sum(x => x.Valor)).ToList();

            ViewBag.MediaSobraGabriel = agrupadoGabriel.Any() ? agrupadoGabriel.Average() : 0m;

            var agrupadoSuely = financeiroData
                .Where(f => f.Dono == "Ela" && f.Data >= dozeMesesAtras)
                .GroupBy(f => new { f.Data.Year, f.Data.Month })
                .Select(g => g.Where(x => x.Tipo == "Entrada").Sum(x => x.Valor) - g.Where(x => x.Tipo == "Despesa").Sum(x => x.Valor)).ToList();

            ViewBag.MediaSobraSuely = agrupadoSuely.Any() ? agrupadoSuely.Average() : 0m;
        }

        private async Task<(decimal valorParcela, decimal amortizacao)> ProcessarParcelaFinanciamento(int filtroMes, int filtroAno, string visao)
        {
            var financiamento = await _context.Financiamentos.Include(f => f.AportesPontuais).FirstOrDefaultAsync();
            if (financiamento == null) return (0, 0);

            var projecao = _service.GerarSimulacao(financiamento);
            var parcelaDoMes = projecao.FirstOrDefault(p => p.Data.Month == filtroMes && p.Data.Year == filtroAno);
            if (parcelaDoMes == null) return (0, 0);

            bool dividirPorDois = visao == "Gabriel" || visao == "Ela";
            decimal parcela = dividirPorDois ? parcelaDoMes.ValorParcela / 2 : parcelaDoMes.ValorParcela;
            decimal amortizacao = dividirPorDois ? parcelaDoMes.Amortizacao / 2 : parcelaDoMes.Amortizacao;

            return (parcela, amortizacao);
        }

        private (decimal pendente, decimal pago) ProcessarStatusContasFixas(List<ContaFixa> contasFixas, List<Financeiro> lancamentos, decimal valorParcelaFinal, bool parcelaPaga)
        {
            decimal pago = 0m;
            foreach (var conta in contasFixas)
            {
                var quitacoes = PlanejamentoFinanceiro.LancamentosDaConta(conta, lancamentos);
                conta.PagoNoMesAtual = quitacoes.Count > 0;
                pago += quitacoes.Sum(q => q.Valor);
            }

            decimal pendente = contasFixas.Where(c => !c.PagoNoMesAtual).Sum(c => c.Valor);
            if (!parcelaPaga) pendente += valorParcelaFinal;

            return (pendente, pago);
        }

        private decimal CalcularRendimentoAtivosRF(List<Carteira> ativosRF)
        {
            decimal total = 0;
            foreach (var rf in ativosRF)
            {
                decimal taxaMensal = (rf.TaxaRentabilidade ?? 0) / 12 / 100;
                total += (rf.Quantidade * rf.PrecoMedio) * taxaMensal * FatorLiquidoIR;
            }
            return total;
        }

        private List<ResumoMesViewModel> GerarResumoMensal(List<Financeiro> financeiroData)
        {
            return financeiroData
                .GroupBy(x => new { x.Data.Year, x.Data.Month })
                .Select(g => new ResumoMesViewModel
                {
                    Ano = g.Key.Year,
                    Mes = g.Key.Month,
                    Entradas = g.Where(x => x.Tipo == "Entrada").Sum(x => x.Valor),
                    Saidas = g.Where(x => x.Tipo == "Despesa").Sum(x => x.Valor)
                })
                .OrderBy(x => x.Ano).ThenBy(x => x.Mes).ToList();
        }

        private decimal CalcularMediaSobraHistorica(List<Financeiro> financeiroData, DateTime dozeMesesAtras, DateTime primeiroDiaMesAtual)
        {
            var dadosHistorico = financeiroData.Where(x => x.Data >= dozeMesesAtras && x.Data < primeiroDiaMesAtual).ToList();
            if (!dadosHistorico.Any()) return 0m;

            var mesesAgrupados = dadosHistorico
                .GroupBy(x => new { x.Data.Month, x.Data.Year })
                .Select(g => new { Sobra = g.Where(x => x.Tipo == "Entrada").Sum(x => x.Valor) - g.Where(x => x.Tipo == "Despesa").Sum(x => x.Valor) })
                .ToList();

            return mesesAgrupados.Average(m => m.Sobra);
        }

        private void GerarDadosGraficos12Meses(List<Financeiro> financeiroData, decimal totalRendimentoliquido, decimal rendimentoLiquidoCaixinha)
        {
            var listaGanhosHistoricos = new List<decimal>();
            var listaLabelsHistoricos = new List<string>();
            var HistoricoLabelsGraficoRV = new List<string>();
            var HistoricoGanhosGraficoRV = new List<decimal>();

            decimal mediaRendimentoFallback = totalRendimentoliquido + rendimentoLiquidoCaixinha;
            DateTime agora = DateTime.Now;

            for (int i = 11; i >= 0; i--)
            {
                var dataAlvo = agora.AddMonths(-i);
                string sufixoMesAno = $"{dataAlvo:MM/yyyy}";

                // Gráfico RF
                var rendimentoRealMes = financeiroData.FirstOrDefault(x => x.Tipo == "Entrada" && x.Categoria == "Investimento" && x.Descricao != null && x.Descricao.ToUpper().Contains("RENDIMENTO AUTOMÁTICO CAIXINHAS") && x.Descricao.Contains(sufixoMesAno));
                if (rendimentoRealMes != null) listaGanhosHistoricos.Add(rendimentoRealMes.Valor);
                else if (i == 0) listaGanhosHistoricos.Add(Math.Round(totalRendimentoliquido + rendimentoLiquidoCaixinha, 2));
                else listaGanhosHistoricos.Add(Math.Round(mediaRendimentoFallback, 2));

                // Gráfico RV
                var proventosDoMesRV = financeiroData.Where(x => x.Tipo == "Entrada" && x.Categoria == "Investimento" && x.Descricao != null && x.Descricao.ToUpper().Contains("RENDIMENTO AUTOMÁTICO RENDA VARIÁVEL") && x.Descricao.Contains(sufixoMesAno)).ToList();
                if (proventosDoMesRV.Any()) HistoricoGanhosGraficoRV.Add(proventosDoMesRV.Sum(x => x.Valor));
                else HistoricoGanhosGraficoRV.Add(0m);

                string nomeMesLabel = dataAlvo.ToString("MMM", System.Globalization.CultureInfo.CreateSpecificCulture("pt-BR")).ToUpper().Replace(".", "");
                string labelFinal = $"{nomeMesLabel}/{dataAlvo:yy}";

                listaLabelsHistoricos.Add(labelFinal);
                HistoricoLabelsGraficoRV.Add(labelFinal);
            }

            ViewBag.HistoricoGanhosGrafico = listaGanhosHistoricos;
            ViewBag.HistoricoLabelsGrafico = listaLabelsHistoricos;
            ViewBag.HistoricoLabelsGraficoRV = HistoricoLabelsGraficoRV;
            ViewBag.HistoricoGanhosGraficoRV = HistoricoGanhosGraficoRV;
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AdicionarContaFixa(string descricao, decimal valor, string categoria, int? diaVencimento, int? mes, int? ano, string visao)
        {
            visao = NormalizarVisao(visao);

            descricao = (descricao ?? string.Empty).Trim();
            if (descricao.Length == 0 || valor <= 0)
            {
                TempData["Erro"] = "Informe a descrição e um valor maior que zero.";
                return RedirectToAction(nameof(Index), new { mes, ano, visao });
            }

            if (await _context.ContasFixas.AnyAsync(c => c.Descricao == descricao && c.Dono == visao))
            {
                TempData["Erro"] = "Já existe uma conta fixa com esse nome.";
                return RedirectToAction(nameof(Index), new { mes, ano, visao });
            }

            var novaConta = new ContaFixa
            {
                Descricao = descricao,
                Valor = valor,
                Categoria = string.IsNullOrEmpty(categoria) ? "Serviços" : categoria,
                EhRecorrente = true,
                Dono = visao,
                DiaVencimento = diaVencimento is >= 1 and <= 31 ? diaVencimento : null
            };

            try
            {
                _context.ContasFixas.Add(novaConta);
                await _context.SaveChangesAsync();
                TempData["Casa"] = "Conta agendada com sucesso!";
            }
            catch
            {
                TempData["Erro"] = "Erro ao salvar a conta.";
            }

            return RedirectToAction(nameof(Index), new { mes, ano, visao });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditarContaFixa(int id, string descricao, decimal valor, int? diaVencimento, int? mes, int? ano, string visao)
        {
            visao = NormalizarVisao(visao);

            descricao = (descricao ?? string.Empty).Trim();
            var conta = await _context.ContasFixas.FindAsync(id);
            if (conta != null && descricao.Length > 0 && valor > 0)
            {
                conta.Descricao = descricao;
                conta.Valor = valor;
                conta.DiaVencimento = diaVencimento is >= 1 and <= 31 ? diaVencimento : null;
                await _context.SaveChangesAsync();
            }
            return RedirectToAction(nameof(Index), new { mes, ano, visao });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SalvarEntradaRecorrente(int? id, string descricao, decimal valor, int? diaRecebimento, int? mes, int? ano, string visao)
        {
            visao = NormalizarVisao(visao);
            descricao = (descricao ?? string.Empty).Trim();
            if (descricao.Length == 0 || descricao.Length > 80 || valor <= 0)
            {
                TempData["Erro"] = "Informe a descrição e um valor maior que zero.";
                return RedirectToAction(nameof(Index), new { mes, ano, visao, abrirSimulador = 1 });
            }

            var dia = diaRecebimento is >= 1 and <= 31 ? diaRecebimento : null;
            var entrada = id.HasValue ? await _context.EntradasRecorrentes.FindAsync(id.Value) : null;
            if (entrada == null)
                _context.EntradasRecorrentes.Add(new EntradaRecorrente { Descricao = descricao, Valor = valor, DiaRecebimento = dia, Dono = visao });
            else
            {
                entrada.Descricao = descricao;
                entrada.Valor = valor;
                entrada.DiaRecebimento = dia;
            }
            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(Index), new { mes, ano, visao, abrirSimulador = 1 });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ExcluirEntradaRecorrente(int id, int? mes, int? ano, string visao)
        {
            visao = NormalizarVisao(visao);
            var entrada = await _context.EntradasRecorrentes.FindAsync(id);
            if (entrada != null)
            {
                _context.EntradasRecorrentes.Remove(entrada);
                await _context.SaveChangesAsync();
            }
            return RedirectToAction(nameof(Index), new { mes, ano, visao, abrirSimulador = 1 });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ExcluirContaFixa(int id, int? mes, int? ano, string visao)
        {
            visao = NormalizarVisao(visao);

            var conta = await _context.ContasFixas.FindAsync(id);
            if (conta != null)
            {
                _context.ContasFixas.Remove(conta);
                await _context.SaveChangesAsync();
            }
            return RedirectToAction(nameof(Index), new { mes, ano, visao });
        }

        // id = conta fixa (vazio no financiamento). O pagamento cai no mês que está aberto na tela.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PagarContaCasa(int? id, string descricao, decimal valor, string categoria, int? mes, int? ano, string visao)
        {
            visao = NormalizarVisao(visao);
            var hoje = DateTime.Today;
            int mesAlvo = mes is >= 1 and <= 12 ? mes.Value : hoje.Month;
            int anoAlvo = ano is >= 2000 and <= 2100 ? ano.Value : hoje.Year;

            descricao = (descricao ?? string.Empty).Trim();
            if (descricao.Length == 0 || valor <= 0)
            {
                TempData["Erro"] = "Conta inválida para pagamento.";
                return RedirectToAction(nameof(Index), new { mes = mesAlvo, ano = anoAlvo, visao });
            }

            string dono = visao;
            ContaFixa? contaFixa = null;
            if (id.HasValue)
            {
                contaFixa = await _context.ContasFixas.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id.Value);
                if (contaFixa != null)
                {
                    dono = contaFixa.Dono;
                    categoria = string.IsNullOrWhiteSpace(categoria) ? contaFixa.Categoria : categoria;
                }
            }

            // Evita pagar duas vezes (duplo clique ou outra aba aberta)
            var doMes = (await _context.Financeiro.Where(f => f.Tipo == "Despesa").ToListAsync())
                .Where(f => f.Data.Month == mesAlvo && f.Data.Year == anoAlvo).ToList();
            bool jaPago = contaFixa != null
                ? PlanejamentoFinanceiro.ContaPaga(contaFixa, doMes)
                : id.HasValue
                    ? PlanejamentoFinanceiro.ContaPaga(descricao, doMes)
                    : PlanejamentoFinanceiro.LancamentosDaParcela(doMes, valor).Count > 0;
            if (jaPago)
            {
                TempData["Erro"] = $"\"{descricao}\" já foi lançada em {mesAlvo:D2}/{anoAlvo}.";
                return RedirectToAction(nameof(Index), new { mes = mesAlvo, ano = anoAlvo, visao });
            }

            bool mesCorrente = mesAlvo == hoje.Month && anoAlvo == hoje.Year;
            int dia = mesCorrente ? hoje.Day : Math.Min(hoje.Day, DateTime.DaysInMonth(anoAlvo, mesAlvo));

            _context.Financeiro.Add(new Financeiro
            {
                Data = new DateTime(anoAlvo, mesAlvo, dia),
                Descricao = descricao,
                Valor = valor,
                Tipo = "Despesa",
                Categoria = string.IsNullOrWhiteSpace(categoria) ? "Moradia" : categoria,
                Pagamento = "Débito",
                Dono = dono,
                ContaFixaId = contaFixa?.Id
            });
            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Index), new { mes = mesAlvo, ano = anoAlvo, visao });
        }

        public async Task<IActionResult> Details(int? id, string visao)
        {
            visao = NormalizarVisao(visao);
            ViewBag.VisaoAtual = visao;

            if (id == null) return NotFound();

            var financeiro = await _context.Financeiro.FirstOrDefaultAsync(m => m.Id == id);
            if (financeiro == null) return NotFound();

            return View(financeiro);
        }

        public IActionResult Create(string visao)
        {
            return RedirectToAction(nameof(Index), new { visao = visao });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(
            Financeiro lancamento,
            string visao,
            int numParcelas = 1,
            IFormFile? comprovante = null,
            DateTime? dataPagamentoCartao = null)
        {
            visao = NormalizarVisao(visao);

            lancamento.Dono = VisoesValidas.Contains(lancamento.Dono) ? lancamento.Dono : visao;

            ModelState.Remove("Dono");

            numParcelas = Math.Clamp(numParcelas, 1, MaxParcelas);

            if (ModelState.IsValid && lancamento.Valor > 0)
            {
                var (nomeAnexo, erroAnexo) = await SalvarAnexoAsync(comprovante);
                if (erroAnexo != null)
                {
                    TempData["Erro"] = erroAnexo;
                    return RedirectToAction(nameof(Index), new { mes = lancamento.Data.Month, ano = lancamento.Data.Year, visao });
                }

                DateTime dataCompra = lancamento.Data.Date;
                DateTime dataBasePagamento = dataCompra;
                int? diaVencimentoFixo = null;

                if (lancamento.Tipo == "Despesa" && PlanejamentoFinanceiro.EhPagamentoCartaoCredito(lancamento.Pagamento))
                {
                    var cartoesAtivos = await _context.CartoesCredito.AsNoTracking().Where(c => c.Ativo).ToListAsync();
                    string? nomeCartao = PlanejamentoFinanceiro.ExtrairNomeCartao(lancamento.Pagamento);
                    CartaoCredito? cartao = !string.IsNullOrWhiteSpace(nomeCartao)
                        ? cartoesAtivos.FirstOrDefault(c => string.Equals(c.Nome, nomeCartao, StringComparison.OrdinalIgnoreCase))
                        : cartoesAtivos.Count(c => c.DiaVencimento.HasValue) == 1
                            ? cartoesAtivos.First(c => c.DiaVencimento.HasValue)
                            : null;

                    if (dataPagamentoCartao.HasValue && dataPagamentoCartao.Value.Year >= 2000)
                    {
                        dataBasePagamento = dataPagamentoCartao.Value.Date;
                        diaVencimentoFixo = cartao?.DiaVencimento ?? dataBasePagamento.Day;
                    }
                    else if (cartao?.DiaVencimento != null)
                    {
                        dataBasePagamento = PlanejamentoFinanceiro.CalcularDataPagamentoCartao(dataCompra, cartao.DiaFechamento, cartao.DiaVencimento);
                        diaVencimentoFixo = cartao.DiaVencimento;
                    }
                }

                string? nota = string.IsNullOrWhiteSpace(lancamento.Nota) ? null : lancamento.Nota.Trim();
                if (dataBasePagamento != dataCompra)
                {
                    string infoCompra = $"Compra em {dataCompra:dd/MM/yyyy}";
                    nota = string.IsNullOrWhiteSpace(nota) ? infoCompra : $"{nota} · {infoCompra}";
                    if (nota.Length > 500) nota = nota[..500];
                }

                Guid? grupo = numParcelas > 1 ? Guid.NewGuid() : null;
                decimal valorParcela = Math.Round(lancamento.Valor / numParcelas, 2);
                decimal resto = lancamento.Valor - valorParcela * numParcelas;

                for (int i = 0; i < numParcelas; i++)
                {
                    DateTime dataParcela;
                    if (i == 0)
                    {
                        dataParcela = dataBasePagamento;
                    }
                    else if (diaVencimentoFixo.HasValue)
                    {
                        var mesAlvo = new DateTime(dataBasePagamento.Year, dataBasePagamento.Month, 1).AddMonths(i);
                        dataParcela = PlanejamentoFinanceiro.DataNoMes(mesAlvo.Year, mesAlvo.Month, diaVencimentoFixo.Value);
                    }
                    else
                    {
                        dataParcela = dataBasePagamento.AddMonths(i);
                    }

                    var novaParcela = new Financeiro
                    {
                        Descricao = numParcelas > 1
                            ? $"{lancamento.Descricao} ({i + 1:D2}/{numParcelas:D2})"
                            : lancamento.Descricao,
                        Valor = i == numParcelas - 1 ? valorParcela + resto : valorParcela,
                        Data = dataParcela,
                        Categoria = lancamento.Categoria,
                        Tipo = lancamento.Tipo,
                        Pagamento = lancamento.Pagamento,
                        Dono = lancamento.Dono,
                        GrupoParcelas = grupo,
                        Nota = nota,
                        Anexo = i == 0 ? nomeAnexo : null // o comprovante fica na 1ª parcela
                    };

                    _context.Add(novaParcela);
                }

                await _context.SaveChangesAsync();

                if (dataBasePagamento != dataCompra)
                {
                    TempData["Casa"] = $"Lançamento no cartão agendado para o vencimento da fatura ({dataBasePagamento:dd/MM/yyyy}).";
                }

                return RedirectToAction(nameof(Index), new { mes = dataBasePagamento.Month, ano = dataBasePagamento.Year, visao = lancamento.Dono });
            }

            TempData["Erro"] = "Preencha todos os campos do lançamento corretamente.";
            return RedirectToAction(nameof(Index), new { mes = lancamento.Data.Month, ano = lancamento.Data.Year, visao = visao });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AdicionarCartao(string nomeCartao, string visao, int? diaFechamento = null, int? diaVencimento = null)
        {
            visao = NormalizarVisao(visao);
            nomeCartao = (nomeCartao ?? string.Empty).Trim();

            if (nomeCartao.Length == 0 || nomeCartao.Length > 50)
                TempData["Erro"] = "Informe o nome do cartão (até 50 caracteres).";
            else if (await _context.CartoesCredito.AnyAsync(c => c.Nome == nomeCartao))
                TempData["Erro"] = "Esse cartão já está cadastrado.";
            else
            {
                _context.CartoesCredito.Add(new CartaoCredito
                {
                    Nome = nomeCartao,
                    DiaFechamento = diaFechamento is >= 1 and <= 31 ? diaFechamento : null,
                    DiaVencimento = diaVencimento is >= 1 and <= 31 ? diaVencimento : null
                });
                await _context.SaveChangesAsync();
                TempData["Casa"] = $"Cartão {nomeCartao} cadastrado.";
            }

            return RedirectToAction(nameof(Index), new { visao });
        }

        public async Task<IActionResult> Edit(int? id, string visao)
        {
            visao = NormalizarVisao(visao);
            ViewBag.VisaoAtual = visao;

            if (id == null) return NotFound();

            var financeiro = await _context.Financeiro.FindAsync(id);
            if (financeiro == null) return NotFound();

            return View(financeiro);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, Financeiro financeiro, string visao, IFormFile? comprovante = null, bool removerAnexo = false)
        {
            visao = NormalizarVisao(visao);

            if (id != financeiro.Id) return NotFound();

            ModelState.Remove("Dono");

            if (ModelState.IsValid)
            {
                var registro = await _context.Financeiro.FirstOrDefaultAsync(x => x.Id == id);
                if (registro == null) return NotFound();

                var (nomeAnexo, erroAnexo) = await SalvarAnexoAsync(comprovante);
                if (erroAnexo != null)
                {
                    TempData["Erro"] = erroAnexo;
                    return RedirectToAction(nameof(Index), new { mes = financeiro.Data.Month, ano = financeiro.Data.Year, visao });
                }

                // Copia só o que o formulário edita: GrupoParcelas, ContaFixaId e Dono não vêm do post e seriam zerados
                registro.Descricao = financeiro.Descricao;
                registro.Valor = financeiro.Valor;
                registro.Data = financeiro.Data;
                registro.Tipo = financeiro.Tipo;
                registro.Categoria = financeiro.Categoria;
                registro.Pagamento = financeiro.Pagamento;
                registro.Nota = string.IsNullOrWhiteSpace(financeiro.Nota) ? null : financeiro.Nota.Trim();

                string? anexoAntigo = registro.Anexo;
                if (nomeAnexo != null) registro.Anexo = nomeAnexo;
                else if (removerAnexo) registro.Anexo = null;

                await _context.SaveChangesAsync();
                if (anexoAntigo != registro.Anexo) await LimparAnexoOrfaoAsync(anexoAntigo);

                return RedirectToAction(nameof(Index), new { mes = financeiro.Data.Month, ano = financeiro.Data.Year, visao = visao });
            }

            TempData["Erro"] = "Falha ao validar os dados da edição.";
            return RedirectToAction(nameof(Index), new { mes = financeiro.Data.Month, ano = financeiro.Data.Year, visao = visao });
        }

        public async Task<IActionResult> Delete(int? id, string visao)
        {
            visao = NormalizarVisao(visao);
            ViewBag.VisaoAtual = visao;

            if (id == null) return NotFound();

            var financeiro = await _context.Financeiro.FirstOrDefaultAsync(m => m.Id == id);
            if (financeiro == null) return NotFound();

            return View(financeiro);
        }


        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id, string visao)
        {
            visao = NormalizarVisao(visao);

            var financeiro = await _context.Financeiro.FindAsync(id);
            int mesRedirect = DateTime.Now.Month;
            int anoRedirect = DateTime.Now.Year;
            string? anexo = null;

            if (financeiro != null)
            {
                mesRedirect = financeiro.Data.Month;
                anoRedirect = financeiro.Data.Year;
                anexo = financeiro.Anexo;
                _context.Financeiro.Remove(financeiro);
            }

            await _context.SaveChangesAsync();
            await LimparAnexoOrfaoAsync(anexo);
            return RedirectToAction(nameof(Index), new { mes = mesRedirect, ano = anoRedirect, visao = visao });
        }

        /// <summary>modo "futuras" cancela só as parcelas após hoje; "todas" apaga a compra inteira.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ExcluirParcelamento(Guid grupo, string modo, int? mes, int? ano, string visao)
        {
            visao = NormalizarVisao(visao);
            var hoje = DateTime.Today;

            var query = _context.Financeiro.Where(f => f.GrupoParcelas == grupo);
            if (visao != "Casal") query = query.Where(f => f.Dono == visao || f.Dono == "Casal");

            var parcelas = await query.ToListAsync();
            if (modo != "todas") parcelas = parcelas.Where(p => p.Data.Date > hoje).ToList();

            if (parcelas.Count == 0)
            {
                TempData["Erro"] = "Nenhuma parcela encontrada para cancelar.";
                return RedirectToAction(nameof(Index), new { mes, ano, visao });
            }

            var anexos = parcelas.Select(p => p.Anexo).Where(a => !string.IsNullOrWhiteSpace(a)).Distinct().ToList();
            _context.Financeiro.RemoveRange(parcelas);
            await _context.SaveChangesAsync();
            foreach (var a in anexos) await LimparAnexoOrfaoAsync(a);

            TempData["Casa"] = modo == "todas"
                ? $"Compra parcelada excluída ({parcelas.Count} lançamentos)."
                : $"{parcelas.Count} parcela(s) futura(s) cancelada(s).";
            return RedirectToAction(nameof(Index), new { mes, ano, visao });
        }

        // GET: Financeiros/Fechamento?mes=&ano=  (padrão: mês anterior)
        public async Task<IActionResult> Fechamento(int? mes, int? ano, string visao)
        {
            visao = NormalizarVisao(visao);
            ViewBag.VisaoAtual = visao;

            var padrao = DateTime.Today.AddMonths(-1);
            int m = mes is >= 1 and <= 12 ? mes.Value : padrao.Month;
            int a = ano is >= 2000 and <= 2100 ? ano.Value : padrao.Year;

            var (queryFinanceiro, _, _) = InicializarQueriesFiltradas(visao);
            var lancamentos = await queryFinanceiro.AsNoTracking().ToListAsync();
            var tetos = await _context.OrcamentosCategoria.AsNoTracking().Where(o => o.Dono == visao).ToListAsync();

            return View(PlanejamentoFinanceiro.Fechar(lancamentos, tetos, a, m));
        }

        // ---------- Integração Meu Pluggy (Contas Bancárias & Cartão de Crédito) ----------

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> BuscarTransacoesPluggy([FromBody] PluggyPreviaTransacoesRequestDto? request, CancellationToken ct)
        {
            try
            {
                request ??= new PluggyPreviaTransacoesRequestDto();
                request.Visao = NormalizarVisao(request.Visao);

                var previa = await _pluggyFinanceiro.GerarPreviaTransacoesAsync(request, ct);
                return Json(previa);
            }
            catch (Exception ex)
            {
                string detalhe = ex.InnerException?.Message ?? ex.Message;
                return Json(new PluggyPreviaTransacoesResultadoDto
                {
                    Sucesso = false,
                    Mensagem = $"Erro ao buscar transações: {detalhe}"
                });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ImportarTransacoesPluggy([FromBody] PluggyImportarTransacoesRequestDto? request, CancellationToken ct)
        {
            try
            {
                request ??= new PluggyImportarTransacoesRequestDto();
                request.Visao = NormalizarVisao(request.Visao);

                var resultado = await _pluggyFinanceiro.ImportarTransacoesAsync(request, ct);
                if (resultado.Sucesso && (resultado.Importadas > 0 || resultado.Atualizadas > 0))
                {
                    TempData["Casa"] = resultado.Mensagem;
                }
                return Json(resultado);
            }
            catch (Exception ex)
            {
                string detalhe = ex.InnerException?.Message ?? ex.Message;
                return Json(new PluggyImportarTransacoesResultadoDto
                {
                    Sucesso = false,
                    Mensagem = $"Erro ao salvar no banco: {detalhe}"
                });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SincronizarDespesasPluggyAgora(int mes, int ano, string visao, CancellationToken ct)
        {
            visao = NormalizarVisao(visao);
            int m = mes is >= 1 and <= 12 ? mes : DateTime.Today.Month;
            int a = ano is >= 2000 and <= 2100 ? ano : DateTime.Today.Year;
            var inicioMes = new DateTime(a, m, 1);
            var fimMes = inicioMes.AddMonths(1).AddDays(-1);

            var resultado = await _pluggyFinanceiro.SincronizarDespesasAutomaticoAsync(inicioMes, fimMes, ct);
            if (resultado.Sucesso)
                TempData["Casa"] = resultado.Mensagem;
            else
                TempData["Erro"] = resultado.Mensagem;

            return RedirectToAction(nameof(Index), new { mes = m, ano = a, visao });
        }

        private bool FinanceiroExists(int id)
        {
            return _context.Financeiro.Any(e => e.Id == id);
        }
    }
}