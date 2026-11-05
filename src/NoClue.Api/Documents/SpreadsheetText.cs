using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace NoClue.Api.Documents;

/// <summary>
/// Turns spreadsheets into text the agents can search and quote.
/// Each sheet becomes a "page": "[page N]" (so search and citations work like PDF pages) and "## Sheet: Name".
/// A table sheet becomes one line per row with header names: "Requirements row 12 | ID: FR-16 | Priority: MUST | ...".
/// A sheet with one used column (free text) becomes plain paragraphs. Cell text is kept verbatim so quotes match.
/// </summary>
public static partial class SpreadsheetText
{
    private const int MaxRowsPerSheet = 3000;

    public static TextExtract.Result Xlsx(byte[] bytes)
    {
        using var ms = new MemoryStream(bytes);
        using var doc = SpreadsheetDocument.Open(ms, false);
        var wb = doc.WorkbookPart ?? throw new InvalidOperationException("The workbook has no content.");
        var shared = wb.SharedStringTablePart?.SharedStringTable?.Elements<SharedStringItem>().Select(s => s.InnerText).ToList() ?? [];
        var dateStyles = DateStyleIndexes(wb);

        var sb = new StringBuilder();
        var pageNo = 0;
        foreach (var sheet in wb.Workbook.Sheets?.Elements<Sheet>() ?? [])
        {
            if (sheet.Id?.Value is not { } relId || wb.GetPartById(relId) is not WorksheetPart part) continue;
            var rows = new List<(int RowNo, SortedDictionary<int, string> Cells)>();
            foreach (var row in part.Worksheet.Descendants<Row>())
            {
                var cells = new SortedDictionary<int, string>();
                foreach (var c in row.Elements<Cell>())
                {
                    var value = CellText(c, shared, dateStyles);
                    if (!string.IsNullOrWhiteSpace(value)) cells[ColumnIndex(c.CellReference?.Value)] = value.Trim();
                }
                if (cells.Count > 0) rows.Add(((int)(row.RowIndex?.Value ?? (uint)(rows.Count + 1)), cells));
            }
            if (rows.Count == 0) continue;
            pageNo++;
            AppendSheet(sb, pageNo, sheet.Name?.Value ?? $"Sheet{pageNo}", rows, sheet.State?.Value == SheetStateValues.Hidden);
        }
        return new(sb.ToString().Replace("\r\n", "\n").Trim(), pageNo);
    }

    public static TextExtract.Result Csv(string text, string name)
    {
        var rows = new List<(int, SortedDictionary<int, string>)>();
        var rowNo = 0;
        var delimiter = text.Count(ch => ch == ';') > text.Count(ch => ch == ',') ? ';' : ',';
        foreach (var fields in ParseCsv(text, delimiter))
        {
            rowNo++;
            var cells = new SortedDictionary<int, string>();
            for (var i = 0; i < fields.Count; i++)
                if (!string.IsNullOrWhiteSpace(fields[i])) cells[i + 1] = fields[i].Trim();
            if (cells.Count > 0) rows.Add((rowNo, cells));
        }
        var sb = new StringBuilder();
        if (rows.Count > 0) AppendSheet(sb, 1, name, rows, hidden: false);
        return new(sb.ToString().Trim(), rows.Count > 0 ? 1 : 0);
    }

    private static void AppendSheet(StringBuilder sb, int pageNo, string sheetName, List<(int RowNo, SortedDictionary<int, string> Cells)> rows, bool hidden)
    {
        if (sb.Length > 0) sb.Append("\n\n");
        sb.Append($"[page {pageNo}]\n## Sheet: {sheetName}{(hidden ? " (hidden)" : "")}\n\n");

        var usedColumns = rows.SelectMany(r => r.Cells.Keys).Distinct().Count();
        if (usedColumns == 1)
        {
            // free-text sheet: one paragraph per cell
            foreach (var (_, cells) in rows.Take(MaxRowsPerSheet)) sb.Append(cells.Values.First()).Append("\n\n");
            return;
        }

        // header = first row with at least two short text cells
        var headerAt = rows.FindIndex(r => r.Cells.Count >= 2 && r.Cells.Values.All(v => v.Length <= 60 && !double.TryParse(v, NumberStyles.Any, CultureInfo.InvariantCulture, out _)));
        Dictionary<int, string> header = headerAt >= 0 ? rows[headerAt].Cells.ToDictionary(k => k.Key, v => v.Value) : [];
        if (headerAt > 0)
        {
            // title lines above the header (e.g. "Annex A – Requirements")
            foreach (var (_, cells) in rows.Take(headerAt)) sb.Append(string.Join(" ", cells.Values)).Append('\n');
            sb.Append('\n');
        }
        if (header.Count > 0) sb.Append("Columns: ").Append(string.Join(" | ", header.OrderBy(h => h.Key).Select(h => h.Value))).Append("\n\n");

        var count = 0;
        foreach (var (rowNo, cells) in rows.Skip(headerAt + 1))
        {
            if (++count > MaxRowsPerSheet) { sb.Append($"(… {rows.Count - headerAt - 1 - MaxRowsPerSheet} more rows not shown)\n"); break; }
            sb.Append($"{sheetName} row {rowNo}");
            foreach (var (col, value) in cells)
                sb.Append(" | ").Append(header.TryGetValue(col, out var h) ? h : ColumnName(col)).Append(": ").Append(value);
            // a blank line after rows with long text keeps passages readable for search
            sb.Append(cells.Values.Any(v => v.Length > 200 || v.Contains('\n')) ? "\n\n" : "\n");
        }
    }

    private static string CellText(Cell c, List<string> shared, HashSet<uint> dateStyles)
    {
        var type = c.DataType?.Value;
        if (type == CellValues.InlineString) return c.InlineString?.InnerText ?? "";
        var raw = c.CellValue?.Text ?? "";
        if (type == CellValues.SharedString) return int.TryParse(raw, out var i) && i < shared.Count ? shared[i] : "";
        if (type == CellValues.Boolean) return raw == "1" ? "TRUE" : "FALSE";
        if (type == CellValues.String || type == CellValues.Error) return raw;
        if (raw.Length > 0 && c.StyleIndex?.Value is uint s && dateStyles.Contains(s)
            && double.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out var oa))
        {
            var d = DateTime.FromOADate(oa);
            return d.TimeOfDay == TimeSpan.Zero ? d.ToString("yyyy-MM-dd") : d.ToString("yyyy-MM-dd HH:mm");
        }
        return raw;
    }

    /// <summary>Style indexes whose number format is a date (built-in 14–22, 45–47 or a custom format with d/m/y).</summary>
    private static HashSet<uint> DateStyleIndexes(WorkbookPart wb)
    {
        var result = new HashSet<uint>();
        var styles = wb.WorkbookStylesPart?.Stylesheet;
        if (styles?.CellFormats is null) return result;
        var custom = styles.NumberingFormats?.Elements<NumberingFormat>()
            .Where(f => f.NumberFormatId?.Value is not null)
            .ToDictionary(f => f.NumberFormatId!.Value, f => f.FormatCode?.Value ?? "") ?? [];
        uint index = 0;
        foreach (var cf in styles.CellFormats.Elements<CellFormat>())
        {
            var id = cf.NumberFormatId?.Value ?? 0;
            var isDate = id is >= 14 and <= 22 or >= 45 and <= 47
                || (custom.TryGetValue(id, out var code) && DateCode().IsMatch(BracketsAndQuotes().Replace(code, "")));
            if (isDate) result.Add(index);
            index++;
        }
        return result;
    }

    private static int ColumnIndex(string? cellRef)
    {
        if (string.IsNullOrEmpty(cellRef)) return 0;
        var n = 0;
        foreach (var ch in cellRef)
        {
            if (!char.IsLetter(ch)) break;
            n = n * 26 + (char.ToUpperInvariant(ch) - 'A' + 1);
        }
        return n;
    }

    private static string ColumnName(int index)
    {
        var name = "";
        while (index > 0) { var m = (index - 1) % 26; name = (char)('A' + m) + name; index = (index - 1) / 26; }
        return name.Length > 0 ? name : "?";
    }

    private static IEnumerable<List<string>> ParseCsv(string text, char delimiter)
    {
        var field = new StringBuilder();
        var row = new List<string>();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (quoted)
            {
                if (ch == '"' && i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else if (ch == '"') quoted = false;
                else field.Append(ch);
            }
            else if (ch == '"') quoted = true;
            else if (ch == delimiter) { row.Add(field.ToString()); field.Clear(); }
            else if (ch == '\n' || ch == '\r')
            {
                if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(field.ToString()); field.Clear();
                yield return row;
                row = [];
            }
            else field.Append(ch);
        }
        if (field.Length > 0 || row.Count > 0) { row.Add(field.ToString()); yield return row; }
    }

    [GeneratedRegex("[dmy]", RegexOptions.IgnoreCase)]
    private static partial Regex DateCode();

    [GeneratedRegex("\\[[^\\]]*\\]|\"[^\"]*\"")]
    private static partial Regex BracketsAndQuotes();
}
