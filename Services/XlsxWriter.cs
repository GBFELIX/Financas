using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace Acoes_Fiis.Services
{
    /// <summary>Estilos disponíveis. A ordem do enum é o índice em cellXfs (styles.xml).</summary>
    public enum Fmt
    {
        Padrao = 0,
        Cabecalho,
        Texto,
        Moeda,
        Data,
        Percentual,
        Inteiro,
        Decimal,
        TotalTexto,
        TotalMoeda,
        TotalPercentual,
        TotalInteiro,
        Titulo,
        Subtitulo,
        TextoNegrito,
        MoedaNegrito,
        TextoCentro
    }

    public readonly record struct Celula(object? Valor, Fmt Estilo, string? Formula = null)
    {
        public static Celula T(string? s, Fmt f = Fmt.Texto) => new(s, f);
        public static Celula M(decimal v, Fmt f = Fmt.Moeda) => new(v, f);
        public static Celula D(DateTime v, Fmt f = Fmt.Data) => new(v, f);
        /// <summary>Percentual em pontos (12,5 = 12,5%); gravado como fração.</summary>
        public static Celula P(decimal pontos, Fmt f = Fmt.Percentual) => new(pontos / 100m, f);
        public static Celula N(int v, Fmt f = Fmt.Inteiro) => new(v, f);
        public static Celula F(string formula, Fmt f = Fmt.Moeda) => new(null, f, formula);
        public static Celula H(string s) => new(s, Fmt.Cabecalho);
        public static Celula Vazia(Fmt f = Fmt.Padrao) => new(null, f);
    }

    public class Planilha
    {
        public string Nome { get; }
        public List<double> Larguras { get; } = new();
        public int LinhasCongeladas { get; set; }
        public string? CorAba { get; set; }
        internal string? AutoFiltro { get; private set; }
        internal List<Celula[]> Linhas { get; } = new();

        public Planilha(string nome)
        {
            Nome = nome;
        }

        /// <summary>Número da próxima linha a ser escrita (base 1).</summary>
        public int ProximaLinha => Linhas.Count + 1;

        public Planilha Linha(params Celula[] celulas)
        {
            Linhas.Add(celulas);
            return this;
        }

        public Planilha EmBranco()
        {
            Linhas.Add(Array.Empty<Celula>());
            return this;
        }

        public Planilha Colunas(params double[] larguras)
        {
            Larguras.Clear();
            Larguras.AddRange(larguras);
            return this;
        }

        public Planilha Filtro(int linhaCabecalho, int ultimaLinha, int totalColunas)
        {
            AutoFiltro = $"A{linhaCabecalho}:{Xlsx.Coluna(totalColunas)}{Math.Max(linhaCabecalho, ultimaLinha)}";
            return this;
        }
    }

    /// <summary>Gerador mínimo de .xlsx (OpenXML puro, sem dependências): estilos, fórmulas, filtro e painel congelado.</summary>
    public class Xlsx
    {
        private readonly List<Planilha> _planilhas = new();
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public Planilha Adicionar(string nome)
        {
            var p = new Planilha(LimparNomeAba(nome, _planilhas.Count + 1));
            _planilhas.Add(p);
            return p;
        }

        public static string Coluna(int numero)
        {
            var sb = new StringBuilder();
            while (numero > 0)
            {
                int resto = (numero - 1) % 26;
                sb.Insert(0, (char)('A' + resto));
                numero = (numero - 1) / 26;
            }
            return sb.ToString();
        }

        private static string LimparNomeAba(string nome, int indice)
        {
            var invalidos = new[] { '\\', '/', '?', '*', '[', ']', ':' };
            var limpo = new string((nome ?? string.Empty).Where(c => !invalidos.Contains(c)).ToArray()).Trim();
            if (limpo.Length == 0) limpo = "Planilha" + indice;
            return limpo.Length > 31 ? limpo[..31] : limpo;
        }

        private static string Esc(string? texto)
        {
            if (string.IsNullOrEmpty(texto)) return string.Empty;
            var sb = new StringBuilder(texto.Length);
            foreach (char c in texto)
            {
                bool valido = c == '\t' || c == '\n' || c == '\r' || (c >= 0x20 && c != '￾' && c != '￿');
                if (!valido) continue;
                sb.Append(c switch { '&' => "&amp;", '<' => "&lt;", '>' => "&gt;", '"' => "&quot;", _ => c.ToString() });
            }
            return sb.ToString();
        }

        public byte[] Gerar()
        {
            if (_planilhas.Count == 0) Adicionar("Planilha1");

            using var memoria = new MemoryStream();
            using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, leaveOpen: true))
            {
                Escrever(zip, "[Content_Types].xml", ContentTypes());
                Escrever(zip, "_rels/.rels",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                    "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>" +
                    "</Relationships>");
                Escrever(zip, "xl/workbook.xml", Workbook());
                Escrever(zip, "xl/_rels/workbook.xml.rels", WorkbookRels());
                Escrever(zip, "xl/styles.xml", Styles());

                for (int i = 0; i < _planilhas.Count; i++)
                    Escrever(zip, $"xl/worksheets/sheet{i + 1}.xml", Sheet(_planilhas[i]));
            }
            return memoria.ToArray();
        }

        private static void Escrever(ZipArchive zip, string caminho, string conteudo)
        {
            var entrada = zip.CreateEntry(caminho, CompressionLevel.Optimal);
            using var stream = entrada.Open();
            var bytes = new UTF8Encoding(false).GetBytes(conteudo);
            stream.Write(bytes, 0, bytes.Length);
        }

        private string ContentTypes()
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">");
            sb.Append("<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>");
            sb.Append("<Default Extension=\"xml\" ContentType=\"application/xml\"/>");
            sb.Append("<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>");
            sb.Append("<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>");
            for (int i = 1; i <= _planilhas.Count; i++)
                sb.Append($"<Override PartName=\"/xl/worksheets/sheet{i}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
            sb.Append("</Types>");
            return sb.ToString();
        }

        private string Workbook()
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">");
            sb.Append("<bookViews><workbookView xWindow=\"0\" yWindow=\"0\" windowWidth=\"28800\" windowHeight=\"15000\"/></bookViews>");
            sb.Append("<sheets>");
            for (int i = 0; i < _planilhas.Count; i++)
                sb.Append($"<sheet name=\"{Esc(_planilhas[i].Nome)}\" sheetId=\"{i + 1}\" r:id=\"rId{i + 1}\"/>");
            sb.Append("</sheets>");
            sb.Append("<calcPr calcId=\"191029\" fullCalcOnLoad=\"1\"/>");
            sb.Append("</workbook>");
            return sb.ToString();
        }

        private string WorkbookRels()
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
            for (int i = 1; i <= _planilhas.Count; i++)
                sb.Append($"<Relationship Id=\"rId{i}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet{i}.xml\"/>");
            sb.Append($"<Relationship Id=\"rId{_planilhas.Count + 1}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>");
            sb.Append("</Relationships>");
            return sb.ToString();
        }

        // Fontes: 0 normal | 1 negrito branco | 2 negrito | 3 título | 4 itálico cinza
        // Fills: 0 nenhum | 1 gray125 (obrigatório) | 2 azul escuro | 3 cinza claro
        // Bordas: 0 nenhuma | 1 linha inferior suave | 2 linha superior
        // numFmt: 164 moeda | 165 data | 166 percentual
        private static string Styles()
        {
            static string Xf(int numFmt, int font, int fill, int border, string? alinhamento = null) =>
                $"<xf numFmtId=\"{numFmt}\" fontId=\"{font}\" fillId=\"{fill}\" borderId=\"{border}\" xfId=\"0\"" +
                $"{(numFmt != 0 ? " applyNumberFormat=\"1\"" : "")}{(font != 0 ? " applyFont=\"1\"" : "")}" +
                $"{(fill != 0 ? " applyFill=\"1\"" : "")}{(border != 0 ? " applyBorder=\"1\"" : "")}" +
                (alinhamento == null ? "/>" : $" applyAlignment=\"1\"><alignment {alinhamento}/></xf>");

            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">");

            sb.Append("<numFmts count=\"3\">");
            sb.Append("<numFmt numFmtId=\"164\" formatCode=\"&quot;R$&quot;\\ #,##0.00;[Red]\\-&quot;R$&quot;\\ #,##0.00\"/>");
            sb.Append("<numFmt numFmtId=\"165\" formatCode=\"dd/mm/yyyy\"/>");
            sb.Append("<numFmt numFmtId=\"166\" formatCode=\"0.0%\"/>");
            sb.Append("</numFmts>");

            sb.Append("<fonts count=\"5\">");
            sb.Append("<font><sz val=\"11\"/><color rgb=\"FF1E293B\"/><name val=\"Calibri\"/><family val=\"2\"/></font>");
            sb.Append("<font><b/><sz val=\"11\"/><color rgb=\"FFFFFFFF\"/><name val=\"Calibri\"/><family val=\"2\"/></font>");
            sb.Append("<font><b/><sz val=\"11\"/><color rgb=\"FF1E293B\"/><name val=\"Calibri\"/><family val=\"2\"/></font>");
            sb.Append("<font><b/><sz val=\"16\"/><color rgb=\"FF1E3A8A\"/><name val=\"Calibri\"/><family val=\"2\"/></font>");
            sb.Append("<font><i/><sz val=\"10\"/><color rgb=\"FF64748B\"/><name val=\"Calibri\"/><family val=\"2\"/></font>");
            sb.Append("</fonts>");

            sb.Append("<fills count=\"4\">");
            sb.Append("<fill><patternFill patternType=\"none\"/></fill>");
            sb.Append("<fill><patternFill patternType=\"gray125\"/></fill>");
            sb.Append("<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FF1E3A8A\"/><bgColor indexed=\"64\"/></patternFill></fill>");
            sb.Append("<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFE2E8F0\"/><bgColor indexed=\"64\"/></patternFill></fill>");
            sb.Append("</fills>");

            sb.Append("<borders count=\"3\">");
            sb.Append("<border><left/><right/><top/><bottom/><diagonal/></border>");
            sb.Append("<border><left/><right/><top/><bottom style=\"thin\"><color rgb=\"FFE2E8F0\"/></bottom><diagonal/></border>");
            sb.Append("<border><left/><right/><top style=\"thin\"><color rgb=\"FF64748B\"/></top><bottom/><diagonal/></border>");
            sb.Append("</borders>");

            sb.Append("<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>");

            sb.Append("<cellXfs count=\"17\">");
            sb.Append(Xf(0, 0, 0, 0));                                                          // 0 Padrao
            sb.Append(Xf(0, 1, 2, 0, "horizontal=\"center\" vertical=\"center\" wrapText=\"1\"")); // 1 Cabecalho
            sb.Append(Xf(0, 0, 0, 1));                                                          // 2 Texto
            sb.Append(Xf(164, 0, 0, 1));                                                        // 3 Moeda
            sb.Append(Xf(165, 0, 0, 1, "horizontal=\"center\""));                               // 4 Data
            sb.Append(Xf(166, 0, 0, 1));                                                        // 5 Percentual
            sb.Append(Xf(1, 0, 0, 1));                                                          // 6 Inteiro
            sb.Append(Xf(4, 0, 0, 1));                                                          // 7 Decimal
            sb.Append(Xf(0, 2, 3, 2));                                                          // 8 TotalTexto
            sb.Append(Xf(164, 2, 3, 2));                                                        // 9 TotalMoeda
            sb.Append(Xf(166, 2, 3, 2));                                                        // 10 TotalPercentual
            sb.Append(Xf(1, 2, 3, 2));                                                          // 11 TotalInteiro
            sb.Append(Xf(0, 3, 0, 0));                                                          // 12 Titulo
            sb.Append(Xf(0, 4, 0, 0));                                                          // 13 Subtitulo
            sb.Append(Xf(0, 2, 0, 1));                                                          // 14 TextoNegrito
            sb.Append(Xf(164, 2, 0, 1));                                                        // 15 MoedaNegrito
            sb.Append(Xf(0, 0, 0, 1, "horizontal=\"center\""));                                 // 16 TextoCentro
            sb.Append("</cellXfs>");

            sb.Append("<cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles>");
            sb.Append("</styleSheet>");
            return sb.ToString();
        }

        private string Sheet(Planilha p)
        {
            int maxColunas = p.Linhas.Count == 0 ? 1 : Math.Max(1, p.Linhas.Max(l => l.Length));
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">");

            if (!string.IsNullOrEmpty(p.CorAba))
                sb.Append($"<sheetPr><tabColor rgb=\"{p.CorAba}\"/></sheetPr>");

            sb.Append($"<dimension ref=\"A1:{Coluna(maxColunas)}{Math.Max(1, p.Linhas.Count)}\"/>");

            sb.Append("<sheetViews><sheetView showGridLines=\"0\" workbookViewId=\"0\"");
            if (_planilhas.IndexOf(p) == 0) sb.Append(" tabSelected=\"1\"");
            if (p.LinhasCongeladas > 0)
            {
                sb.Append($"><pane ySplit=\"{p.LinhasCongeladas}\" topLeftCell=\"A{p.LinhasCongeladas + 1}\" activePane=\"bottomLeft\" state=\"frozen\"/>");
                sb.Append($"<selection pane=\"bottomLeft\" activeCell=\"A{p.LinhasCongeladas + 1}\" sqref=\"A{p.LinhasCongeladas + 1}\"/></sheetView>");
            }
            else sb.Append("/>");
            sb.Append("</sheetViews>");

            sb.Append("<sheetFormatPr defaultRowHeight=\"16\"/>");

            if (p.Larguras.Count > 0)
            {
                sb.Append("<cols>");
                for (int i = 0; i < p.Larguras.Count; i++)
                    sb.Append($"<col min=\"{i + 1}\" max=\"{i + 1}\" width=\"{p.Larguras[i].ToString("0.##", Inv)}\" customWidth=\"1\"/>");
                sb.Append("</cols>");
            }

            sb.Append("<sheetData>");
            for (int r = 0; r < p.Linhas.Count; r++)
            {
                var celulas = p.Linhas[r];
                int numeroLinha = r + 1;

                string altura = "";
                if (celulas.Length > 0 && celulas[0].Estilo == Fmt.Cabecalho) altura = " ht=\"24\" customHeight=\"1\"";
                else if (celulas.Length > 0 && celulas[0].Estilo == Fmt.Titulo) altura = " ht=\"30\" customHeight=\"1\"";

                if (celulas.Length == 0) { sb.Append($"<row r=\"{numeroLinha}\"/>"); continue; }

                sb.Append($"<row r=\"{numeroLinha}\"{altura}>");
                for (int c = 0; c < celulas.Length; c++)
                    sb.Append(XmlCelula(celulas[c], $"{Coluna(c + 1)}{numeroLinha}"));
                sb.Append("</row>");
            }
            sb.Append("</sheetData>");

            if (p.AutoFiltro != null) sb.Append($"<autoFilter ref=\"{p.AutoFiltro}\"/>");

            sb.Append("<pageMargins left=\"0.5\" right=\"0.5\" top=\"0.75\" bottom=\"0.75\" header=\"0.3\" footer=\"0.3\"/>");
            sb.Append("<pageSetup orientation=\"landscape\" fitToHeight=\"0\"/>");
            sb.Append("</worksheet>");
            return sb.ToString();
        }

        private static string XmlCelula(Celula c, string referencia)
        {
            int estilo = (int)c.Estilo;

            if (c.Formula != null)
                return $"<c r=\"{referencia}\" s=\"{estilo}\"><f>{Esc(c.Formula.TrimStart('='))}</f></c>";

            switch (c.Valor)
            {
                case null:
                    return $"<c r=\"{referencia}\" s=\"{estilo}\"/>";
                case string s:
                    return $"<c r=\"{referencia}\" s=\"{estilo}\" t=\"inlineStr\"><is><t xml:space=\"preserve\">{Esc(s)}</t></is></c>";
                case DateTime d:
                    return $"<c r=\"{referencia}\" s=\"{estilo}\"><v>{d.ToOADate().ToString("R", Inv)}</v></c>";
                case decimal m:
                    return $"<c r=\"{referencia}\" s=\"{estilo}\"><v>{m.ToString(Inv)}</v></c>";
                case int i:
                    return $"<c r=\"{referencia}\" s=\"{estilo}\"><v>{i.ToString(Inv)}</v></c>";
                case double dbl:
                    return $"<c r=\"{referencia}\" s=\"{estilo}\"><v>{dbl.ToString("R", Inv)}</v></c>";
                default:
                    return $"<c r=\"{referencia}\" s=\"{estilo}\" t=\"inlineStr\"><is><t xml:space=\"preserve\">{Esc(Convert.ToString(c.Valor, Inv))}</t></is></c>";
            }
        }
    }
}
