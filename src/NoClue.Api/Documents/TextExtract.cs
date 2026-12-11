using System.Text;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace NoClue.Api.Documents;

/// <summary>Extracts plain text from pdf, docx, pptx, xlsx, csv, txt and md. PDF pages and slides are prefixed with "[page N]".</summary>
public static class TextExtract
{
    public record Result(string Text, int PageCount);

    public static Result Extract(byte[] bytes, string fileName, string? contentType)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        var ct = contentType?.ToLowerInvariant() ?? "";
        if (ext == ".pdf" || ct == "application/pdf") return Pdf(bytes);
        if (ext == ".docx" || ct.Contains("wordprocessingml")) return Docx(bytes);
        if (ext is ".xlsx" or ".xlsm" || ct.Contains("spreadsheetml")) return SpreadsheetText.Xlsx(bytes);
        if (ext == ".pptx" || ct.Contains("presentationml")) return SlidesText.Pptx(bytes);
        if (ext == ".csv" || ct == "text/csv") return SpreadsheetText.Csv(PlainText(bytes), Path.GetFileNameWithoutExtension(fileName));
        if (ext is ".txt" or ".md" or ".markdown" || ct.StartsWith("text/")) return new(Clean(PlainText(bytes)), 0);
        if (ext == ".xls") throw new NotSupportedException("Old .xls files are not supported. Save the workbook as .xlsx.");
        if (ext is ".ppt" or ".doc") throw new NotSupportedException($"Old {ext} files are not supported. Save the file in the new format ({ext}x).");
        throw new NotSupportedException($"Unsupported file type '{ext}'. Use pdf, docx, pptx, xlsx, csv, txt or md.");
    }

    private static Result Pdf(byte[] bytes)
    {
        using var doc = PdfDocument.Open(bytes);
        var sb = new StringBuilder();
        foreach (var page in doc.GetPages())
        {
            string text;
            try { text = ContentOrderTextExtractor.GetText(page); }
            catch { text = string.Join(" ", page.GetWords().Select(w => w.Text)); }
            if (sb.Length > 0) sb.Append("\n\n");
            sb.Append($"[page {page.Number}]\n").Append(text.Trim());
        }
        return new(Clean(sb.ToString()), doc.NumberOfPages);
    }

    private static Result Docx(byte[] bytes)
    {
        using var ms = new MemoryStream(bytes);
        using var doc = WordprocessingDocument.Open(ms, false);
        var body = doc.MainDocumentPart?.Document?.Body;
        var sb = new StringBuilder();
        if (body is not null)
        {
            foreach (var el in body.ChildElements)
            {
                if (el is Paragraph p) AppendParagraph(sb, p);
                else if (el is Table t)
                {
                    foreach (var row in t.Elements<TableRow>())
                        sb.Append("| ").Append(string.Join(" | ", row.Elements<TableCell>().Select(c => c.InnerText.Trim()))).Append(" |\n");
                    sb.Append('\n');
                }
                else if (!string.IsNullOrWhiteSpace(el.InnerText)) sb.Append(el.InnerText).Append('\n');
            }
        }
        var pages = 0;
        int.TryParse(doc.ExtendedFilePropertiesPart?.Properties?.Pages?.Text, out pages);
        return new(Clean(sb.ToString()), pages);
    }

    private static void AppendParagraph(StringBuilder sb, Paragraph p)
    {
        var text = p.InnerText;
        if (string.IsNullOrWhiteSpace(text)) { sb.Append('\n'); return; }
        var style = p.ParagraphProperties?.ParagraphStyleId?.Val?.Value ?? "";
        if (style.StartsWith("Heading", StringComparison.OrdinalIgnoreCase) && int.TryParse(style[7..], out var level))
            sb.Append(new string('#', Math.Clamp(level, 1, 6))).Append(' ');
        else if (style.Equals("Title", StringComparison.OrdinalIgnoreCase))
            sb.Append("# ");
        else if (p.ParagraphProperties?.NumberingProperties is not null)
            sb.Append("- ");
        sb.Append(text).Append('\n');
    }

    private static string PlainText(byte[] bytes)
    {
        using var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    private static string Clean(string s) => s.Replace("\0", "").Replace("\r\n", "\n").Replace('\r', '\n');
}
