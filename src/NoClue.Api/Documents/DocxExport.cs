using System.Globalization;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using NoClue.Api.Data;

namespace NoClue.Api.Documents;

/// <summary>Builds the proposal DOCX: title page, then each section ("number title" heading + markdown content).</summary>
public static partial class DocxExport
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    public static byte[] Build(Project project, IEnumerable<Section> sections)
    {
        using var ms = new MemoryStream();
        using (var doc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document))
        {
            var main = doc.AddMainDocumentPart();
            var styles = main.AddNewPart<StyleDefinitionsPart>();
            styles.Styles = BuildStyles();

            var body = new Body();
            main.Document = new Document(body);

            // Title page
            for (var i = 0; i < 6; i++) body.Append(new Paragraph());
            body.Append(StyledParagraph("Title", project.Name));
            body.Append(StyledParagraph("Subtitle", $"Proposal for {(project.Customer.Length > 0 ? project.Customer : "the customer")}"));
            if (project.Deadline is DateOnly d) body.Append(StyledParagraph(null, "Submission deadline: " + d.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)));
            if (project.OwnerName.Length > 0) body.Append(StyledParagraph(null, $"Bid owner: {project.OwnerName}"));
            body.Append(StyledParagraph(null, "Generated: " + DateTime.Now.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)));
            // Heading1 has pageBreakBefore, so every section (the first one too) starts on a new page.

            foreach (var s in sections)
            {
                var number = s.Number.Trim();
                var heading = number.Length == 0 || number is "–" or "-" ? s.Title : $"{number} {s.Title}";
                body.Append(StyledParagraph("Heading1", heading));
                AppendMarkdown(body, s.Content);
            }

            body.Append(new SectionProperties(
                new PageSize { Width = 11906U, Height = 16838U },
                new PageMargin { Top = 1417, Right = 1417U, Bottom = 1417, Left = 1417U, Header = 708U, Footer = 708U, Gutter = 0U }));
            main.Document.Save();
        }
        return ms.ToArray();
    }

    private static void AppendMarkdown(Body body, string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            body.Append(StyledParagraph(null, "(no content yet)"));
            return;
        }
        var para = new List<string>();
        void Flush()
        {
            if (para.Count > 0) body.Append(InlineParagraph(null, string.Join(" ", para), null));
            para.Clear();
        }

        foreach (var raw in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.TrimEnd();
            var t = line.TrimStart();
            if (t.Length == 0) { Flush(); continue; }

            var h = HeadingRx().Match(t);
            if (h.Success)
            {
                Flush();
                var level = Math.Min(h.Groups[1].Length + 1, 4); // "#" in content → Heading2
                body.Append(InlineParagraph($"Heading{level}", h.Groups[2].Value, null));
                continue;
            }
            var b = BulletRx().Match(t);
            if (b.Success)
            {
                Flush();
                var depth = Math.Min((line.Length - t.Length) / 2, 3);
                body.Append(InlineParagraph(null, "•\t" + b.Groups[1].Value, new Indentation { Left = (360 + depth * 360).ToString(), Hanging = "360" }));
                continue;
            }
            if (t.StartsWith('|'))
            {
                Flush();
                if (TableSepRx().IsMatch(t)) continue;
                var cells = t.Trim('|').Split('|').Select(c => c.Trim());
                body.Append(InlineParagraph(null, string.Join("   |   ", cells), null));
                continue;
            }
            if (t.StartsWith("---") && t.All(c => c == '-')) { Flush(); continue; }
            para.Add(t);
        }
        Flush();
    }

    private static Paragraph StyledParagraph(string? styleId, string text)
    {
        var p = new Paragraph();
        if (styleId is not null) p.Append(new ParagraphProperties(new ParagraphStyleId { Val = styleId }));
        p.Append(TextRun(text, false));
        return p;
    }

    /// <summary>Paragraph with simple **bold** support.</summary>
    private static Paragraph InlineParagraph(string? styleId, string text, Indentation? indent)
    {
        var p = new Paragraph();
        if (styleId is not null || indent is not null)
        {
            var pp = new ParagraphProperties();
            if (styleId is not null) pp.Append(new ParagraphStyleId { Val = styleId });
            if (indent is not null) pp.Append(indent);
            p.Append(pp);
        }
        var parts = text.Split("**");
        for (var i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length == 0) continue;
            p.Append(TextRun(parts[i], bold: i % 2 == 1 && i < parts.Length - (parts.Length % 2 == 0 ? 1 : 0)));
        }
        return p;
    }

    private static Run TextRun(string text, bool bold)
    {
        var run = new Run();
        if (bold) run.Append(new RunProperties(new Bold()));
        var segments = text.Split('\t');
        for (var i = 0; i < segments.Length; i++)
        {
            if (i > 0) run.Append(new TabChar());
            if (segments[i].Length > 0) run.Append(new Text(segments[i]) { Space = SpaceProcessingModeValues.Preserve });
        }
        return run;
    }

    private static Styles BuildStyles()
    {
        var styles = new Styles(
            new DocDefaults(
                new RunPropertiesDefault(new RunPropertiesBaseStyle(
                    new RunFonts { Ascii = "Calibri", HighAnsi = "Calibri", ComplexScript = "Calibri", EastAsia = "Calibri" },
                    new FontSize { Val = "22" }, new FontSizeComplexScript { Val = "22" })),
                new ParagraphPropertiesDefault(new ParagraphPropertiesBaseStyle(
                    new SpacingBetweenLines { After = "120", Line = "276", LineRule = LineSpacingRuleValues.Auto }))));

        var normal = new Style { Type = StyleValues.Paragraph, StyleId = "Normal", Default = true };
        normal.Append(new StyleName { Val = "Normal" }, new PrimaryStyle());
        styles.Append(normal);
        styles.Append(ParaStyle("Title", "Title", 56, true, "1F3864", 0, 240, null));
        styles.Append(ParaStyle("Subtitle", "Subtitle", 32, false, "404040", 0, 480, null));
        styles.Append(ParaStyle("Heading1", "heading 1", 32, true, "1F3864", 360, 120, 0, pageBreakBefore: true));
        styles.Append(ParaStyle("Heading2", "heading 2", 26, true, "2E74B5", 240, 80, 1));
        styles.Append(ParaStyle("Heading3", "heading 3", 24, true, "2E74B5", 200, 60, 2));
        styles.Append(ParaStyle("Heading4", "heading 4", 22, true, "404040", 160, 40, 3));
        return styles;
    }

    private static Style ParaStyle(string id, string name, int halfPoints, bool bold, string color, int before, int after,
        int? outline, bool pageBreakBefore = false)
    {
        var s = new Style { Type = StyleValues.Paragraph, StyleId = id };
        s.Append(new StyleName { Val = name }, new BasedOn { Val = "Normal" }, new NextParagraphStyle { Val = "Normal" }, new PrimaryStyle());
        var ppr = new StyleParagraphProperties(new KeepNext());
        if (pageBreakBefore) ppr.Append(new PageBreakBefore());
        ppr.Append(new SpacingBetweenLines { Before = before.ToString(), After = after.ToString() });
        if (outline is int o) ppr.Append(new OutlineLevel { Val = o });
        s.Append(ppr);
        var rpr = new StyleRunProperties();
        if (bold) rpr.Append(new Bold());
        rpr.Append(new Color { Val = color }, new FontSize { Val = halfPoints.ToString() }, new FontSizeComplexScript { Val = halfPoints.ToString() });
        s.Append(rpr);
        return s;
    }

    [GeneratedRegex(@"^(#{1,6})\s+(.*)$")] private static partial Regex HeadingRx();
    [GeneratedRegex(@"^[-*+]\s+(.*)$")] private static partial Regex BulletRx();
    [GeneratedRegex(@"^\|?\s*:?-{2,}:?\s*(\|\s*:?-{2,}:?\s*)*\|?$")] private static partial Regex TableSepRx();
}
