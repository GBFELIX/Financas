using Acoes_Fiis.Data;
using Acoes_Fiis.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web;

namespace Acoes_Fiis.Controllers
{
    public class DiaDiaController : Controller
    {
        private const string FoneUm = "5521991944621";
        private const string FoneDois = "5521971681788";

        // Ordem em que as seções aparecem na lista e no texto enviado (mais ou menos a ordem do mercado)
        private static readonly string[] OrdemCategorias =
        {
            "Hortifrúti", "Açougue", "Laticínios", "Padaria", "Mercearia", "Congelados", "Bebidas", "Limpeza", "Higiene", "Outros"
        };

        private readonly Acoes_FiisContext _context;

        public DiaDiaController(Acoes_FiisContext context)
        {
            _context = context;
        }

        // GET: DiaDia ou DiaDia/Index
        public async Task<IActionResult> Index(string visao = "Casal")
        {
            ViewBag.VisaoAtual = visao;

            var itens = await _context.ItensCompras
                .Where(x => x.Dono == visao)
                .OrderBy(x => x.Comprado)
                .ThenBy(x => x.Categoria)
                .ThenBy(x => x.Nome)
                .ToListAsync();

            // Catálogo global (nome -> categoria mais recente) para autocomplete e categoria automática
            var historico = await _context.ItensCompras
                .Select(x => new { x.Nome, x.Categoria })
                .ToListAsync();

            ViewBag.Catalogo = historico
                .Where(x => !string.IsNullOrWhiteSpace(x.Nome))
                .GroupBy(x => x.Nome.Trim(), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Last().Categoria ?? "Outros", StringComparer.OrdinalIgnoreCase);

            return View(itens);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AtualizarQuantidade(int id, int quantidade)
        {
            if (quantidade < 1 || quantidade > 999) return BadRequest();

            var item = await _context.ItensCompras.FindAsync(id);
            if (item == null) return NotFound();

            item.Quantidade = quantidade;
            await _context.SaveChangesAsync();

            return Ok();
        }

        // Se o item já existe na lista do dono: reaproveita (volta de "comprado" ou soma a quantidade) em vez de duplicar.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AdicionarItem(string nome, int quantidade, string categoria, string visao)
        {
            if (string.IsNullOrWhiteSpace(nome)) return BadRequest();

            nome = nome.Trim();
            if (nome.Length > 100) return BadRequest();

            string dono = string.IsNullOrEmpty(visao) ? "Casal" : visao;
            int qtd = Math.Clamp(quantidade, 1, 999);

            var existente = await _context.ItensCompras
                .FirstOrDefaultAsync(x => x.Dono == dono && x.Nome.ToLower() == nome.ToLower());

            if (existente != null)
            {
                existente.Quantidade = existente.Comprado ? qtd : Math.Min(999, existente.Quantidade + qtd);
                existente.Comprado = false;
                await _context.SaveChangesAsync();
                return Json(ParaJson(existente));
            }

            var novoItem = new ItemCompra
            {
                Nome = nome,
                Quantidade = qtd,
                Categoria = string.IsNullOrEmpty(categoria) ? "Outros" : categoria,
                Dono = dono,
                Comprado = false,
                DataCriacao = DateTime.Now
            };

            _context.ItensCompras.Add(novoItem);
            await _context.SaveChangesAsync();

            return Json(ParaJson(novoItem));
        }

        [HttpGet]
        public async Task<IActionResult> ObterLinksWhatsapp(string visao = "Casal")
        {
            var itens = await _context.ItensCompras
                .Where(x => x.Dono == visao)
                .ToListAsync();

            return Json(new
            {
                linkUm = GerarLinkWhatsapp(itens, FoneUm),
                linkDois = GerarLinkWhatsapp(itens, FoneDois)
            });
        }

        // POST: DiaDia/AlternarComprado
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AlternarComprado(int id)
        {
            var item = await _context.ItensCompras.FindAsync(id);
            if (item == null) return NotFound();

            item.Comprado = !item.Comprado;
            await _context.SaveChangesAsync();

            return Ok();
        }

        // POST: DiaDia/DeletarItem
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeletarItem(int id)
        {
            var item = await _context.ItensCompras.FindAsync(id);
            if (item == null) return NotFound();

            _context.ItensCompras.Remove(item);
            await _context.SaveChangesAsync();

            return Ok();
        }

        // POST: DiaDia/RemoverComprados — apaga de vez os itens já comprados da visão
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoverComprados(string visao = "Casal")
        {
            var comprados = await _context.ItensCompras
                .Where(x => x.Dono == visao && x.Comprado)
                .ToListAsync();

            _context.ItensCompras.RemoveRange(comprados);
            await _context.SaveChangesAsync();

            return Ok(new { removidos = comprados.Count });
        }

        private static object ParaJson(ItemCompra i) => new
        {
            id = i.Id,
            nome = i.Nome,
            quantidade = i.Quantidade,
            categoria = i.Categoria,
            comprado = i.Comprado
        };

        // Só os itens que ainda faltam comprar, agrupados por seção
        private string GerarLinkWhatsapp(List<ItemCompra> itens, string telefone)
        {
            var pendentes = itens.Where(x => !x.Comprado).ToList();
            if (!pendentes.Any()) return "";

            var sb = new StringBuilder();
            sb.AppendLine("🛒 *LISTA DE COMPRAS* 🛒");
            sb.AppendLine($"📅 _Atualizada em: {DateTime.Now:dd/MM/yyyy HH:mm}_");
            sb.AppendLine();

            var grupos = pendentes
                .GroupBy(x => string.IsNullOrWhiteSpace(x.Categoria) ? "Outros" : x.Categoria)
                .OrderBy(g => { var i = Array.IndexOf(OrdemCategorias, g.Key); return i < 0 ? int.MaxValue : i; });

            foreach (var grupo in grupos)
            {
                sb.AppendLine($"🔹 *{grupo.Key.ToUpper()}*");
                foreach (var item in grupo.OrderBy(x => x.Nome))
                {
                    sb.AppendLine($"▪️ {item.Quantidade}x {item.Nome}");
                }
                sb.AppendLine();
            }

            return $"https://api.whatsapp.com/send?phone={telefone}&text={HttpUtility.UrlEncode(sb.ToString())}";
        }
    }
}
