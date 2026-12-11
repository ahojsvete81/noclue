using System.Text;
using DocumentFormat.OpenXml.Packaging;
using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

namespace NoClue.Api.Documents;

/// <summary>
/// Turns a PowerPoint deck into text the agents can search and quote. Each slide is a "page" ("[page N]", so search and
/// citations work like PDF pages): the title as "## ", then the text of every shape, table rows as "| a | b |", the text
/// of SmartArt diagrams and the speaker notes. Text is kept verbatim so quotes match.
/// </summary>
public static class SlidesText
{
    public static TextExtract.Result Pptx(byte[] bytes)
    {
        using var ms = new MemoryStream(bytes);
        using var doc = PresentationDocument.Open(ms, false);
        var pres = doc.PresentationPart ?? throw new InvalidOperationException("The presentation has no content.");
        var sb = new StringBuilder();
        var n = 0;
        foreach (var id in pres.Presentation?.SlideIdList?.Elements<P.SlideId>() ?? [])
        {
            if (id.RelationshipId?.Value is not { } rel || pres.GetPartById(rel) is not SlidePart slide) continue;
            n++;
            if (sb.Length > 0) sb.Append("\n\n");
            sb.Append($"[page {n}]\n");
            if (slide.Slide?.Show?.Value == false) sb.Append("(hidden slide)\n");
            AppendSlide(sb, slide);
        }
        return new(sb.ToString().Replace("\0", "").Replace("\r\n", "\n").Replace('\r', '\n').Trim(), n);
    }

    private static void AppendSlide(StringBuilder sb, SlidePart slide)
    {
        var tree = slide.Slide?.CommonSlideData?.ShapeTree;
        if (tree is null) return;
        var shapes = tree.Descendants<P.Shape>().ToList();

        // the title first, whatever its place in the shape tree
        var title = shapes.FirstOrDefault(IsTitle);
        var titleText = title is null ? "" : ShapeText(title).Replace('\n', ' ').Trim();
        if (titleText.Length > 0) sb.Append("## ").Append(titleText).Append("\n\n");

        foreach (var el in tree.Descendants())
        {
            if (el is P.Shape s && s != title)
            {
                var text = ShapeText(s);
                if (text.Length > 0) sb.Append(text).Append("\n\n");
            }
            else if (el is P.GraphicFrame frame && frame.Descendants<A.Table>().FirstOrDefault() is { } table)
            {
                foreach (var row in table.Elements<A.TableRow>())
                {
                    var cells = row.Elements<A.TableCell>().Select(c => Paragraphs(c.Descendants<A.Paragraph>()).Replace('\n', ' ').Trim()).ToList();
                    if (cells.Any(c => c.Length > 0)) sb.Append("| ").Append(string.Join(" | ", cells)).Append(" |\n");
                }
                sb.Append('\n');
            }
        }

        // SmartArt diagrams keep their text in their own part
        foreach (var data in slide.DiagramDataParts)
        {
            var text = Paragraphs(data.RootElement?.Descendants<A.Paragraph>() ?? []);
            if (text.Length > 0) sb.Append(text).Append("\n\n");
        }

        // speaker notes: the body text, not the slide image or the page number
        if (slide.NotesSlidePart?.NotesSlide?.CommonSlideData?.ShapeTree is { } notes)
        {
            var text = string.Join("\n", notes.Descendants<P.Shape>().Where(IsNotesBody).Select(ShapeText).Where(t => t.Length > 0)).Trim();
            if (text.Length > 0) sb.Append("Notes: ").Append(text).Append("\n\n");
        }
    }

    private static bool IsNotesBody(P.Shape s)
    {
        var placeholder = s.NonVisualShapeProperties?.ApplicationNonVisualDrawingProperties?.PlaceholderShape;
        return placeholder is null || placeholder.Type?.Value is null || placeholder.Type.Value == P.PlaceholderValues.Body;
    }

    private static bool IsTitle(P.Shape s)
        => s.NonVisualShapeProperties?.ApplicationNonVisualDrawingProperties?.PlaceholderShape?.Type?.Value is { } t
           && (t == P.PlaceholderValues.Title || t == P.PlaceholderValues.CenteredTitle);

    private static string ShapeText(P.Shape s) => s.TextBody is { } body ? Paragraphs(body.Elements<A.Paragraph>()) : "";

    /// <summary>Paragraphs one per line, line breaks kept, empty paragraphs dropped.</summary>
    private static string Paragraphs(IEnumerable<A.Paragraph> paragraphs)
    {
        var lines = new List<string>();
        foreach (var p in paragraphs)
        {
            var sb = new StringBuilder();
            foreach (var child in p.ChildElements)
                switch (child)
                {
                    case A.Run r: sb.Append(r.Text?.Text); break;
                    case A.Field f: sb.Append(f.Text?.Text); break;
                    case A.Break: sb.Append('\n'); break;
                }
            var line = sb.ToString().Replace('\u000B', '\n').Trim();
            if (line.Length > 0) lines.Add(line);
        }
        return string.Join("\n", lines).Trim();
    }
}
