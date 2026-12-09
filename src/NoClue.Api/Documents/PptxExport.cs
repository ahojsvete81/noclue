using System.Globalization;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Presentation;
using NoClue.Api.Data;
using A = DocumentFormat.OpenXml.Drawing;

namespace NoClue.Api.Documents;

/// <summary>
/// Builds the presentation (16:9) for the parts of the outline delivered as slides: a title slide, then per part a
/// divider slide and one slide per "### title" block of its markdown (bullets, short text, table rows as lines).
/// Speaker notes ("> Notes: ...") are kept as a small grey footer line. Self-contained: theme, master and layout are
/// generated, no template file.
/// </summary>
public static partial class PptxExport
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.presentationml.presentation";

    private const long W = 12192000, H = 6858000;   // 16:9 in EMU
    private const int MaxLines = 7, MaxTableRows = 7;
    private const string Ink = "1F2430", Muted = "6B7280", Accent = "5B4FE0", Soft = "EEF0FF";

    private sealed record SlideSpec(string Title, List<string> Lines, string? Kicker, string? Footer, bool Divider, List<List<string>>? Table = null);

    public static byte[] Build(Project project, IEnumerable<Section> sections)
    {
        var slides = new List<SlideSpec>
        {
            new(project.Name, [$"Proposal for {(project.Customer.Length > 0 ? project.Customer : "the customer")}",
                project.Deadline is { } d ? "Submission " + d.ToString("d MMMM yyyy", CultureInfo.InvariantCulture) : ""],
                null, project.OwnerName.Length > 0 ? $"Bid owner: {project.OwnerName}" : null, Divider: true),
        };
        foreach (var s in sections)
        {
            var number = s.Number.Trim() is "–" or "-" or "" ? "" : s.Number.Trim() + "  ";
            slides.Add(new SlideSpec(number + s.Title, string.IsNullOrWhiteSpace(s.RfpRef) ? [] : [s.RfpRef!], null, null, Divider: true));
            slides.AddRange(SlidesFromMarkdown(s.Title, s.Content));
        }

        using var ms = new MemoryStream();
        using (var doc = PresentationDocument.Create(ms, PresentationDocumentType.Presentation))
        {
            var pres = doc.AddPresentationPart();
            pres.Presentation = new Presentation();
            var (master, layout) = CreateMasterAndLayout(pres);
            var slideIds = new SlideIdList();
            uint id = 256;
            foreach (var spec in slides)
            {
                var part = pres.AddNewPart<SlidePart>();
                part.AddPart(layout);
                part.Slide = BuildSlide(spec);
                slideIds.Append(new SlideId { Id = id++, RelationshipId = pres.GetIdOfPart(part) });
            }
            pres.Presentation.Append(
                new SlideMasterIdList(new SlideMasterId { Id = 2147483648U, RelationshipId = pres.GetIdOfPart(master) }),
                slideIds,
                new SlideSize { Cx = (int)W, Cy = (int)H },
                new NotesSize { Cx = 6858000, Cy = 9144000 },
                new DefaultTextStyle());
            pres.Presentation.Save();
        }
        return ms.ToArray();
    }

    /// <summary>Content slides the markdown of a slides part turns into (without the part's divider slide).</summary>
    public static int CountSlides(string? markdown) => string.IsNullOrWhiteSpace(markdown) ? 0 : SlidesFromMarkdown("", markdown).Count();

    // ---------- markdown → slides ----------

    [GeneratedRegex(@"^#{1,6}\s+(.*)$")] private static partial Regex HeadingRx();
    [GeneratedRegex(@"^[-*+]\s+(.*)$|^\d+[.)]\s+(.*)$")] private static partial Regex BulletRx();
    [GeneratedRegex(@"^\|?\s*:?-{2,}")] private static partial Regex TableSepRx();
    [GeneratedRegex(@"^>\s*(notes?|speaker notes?)\s*:\s*(.*)$", RegexOptions.IgnoreCase)] private static partial Regex NotesRx();

    private static IEnumerable<SlideSpec> SlidesFromMarkdown(string partTitle, string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown)) { yield return new SlideSpec(partTitle, ["(no content yet)"], null, null, false); yield break; }
        string? title = null;
        var lines = new List<string>();
        var table = new List<List<string>>();
        string? notes = null;
        var any = false;
        IEnumerable<SlideSpec> Emit()
        {
            if (title is null && lines.Count == 0 && table.Count == 0) yield break;
            var t = title ?? partTitle;
            if (table.Count > 0)
            {
                // a table slide: at most 2 lines of text above, the table below (more rows → continuation slides)
                var head = table[0];
                var body = table.Skip(1).ToList();
                for (var i = 0; i < Math.Max(1, body.Count); i += MaxTableRows)
                    yield return new SlideSpec(i == 0 ? t : t + " (cont.)", i == 0 ? lines.Take(2).ToList() : [], null, notes, false,
                        [head, .. body.Skip(i).Take(MaxTableRows)]);
                if (lines.Count > 2)
                    yield return new SlideSpec(t + " (cont.)", lines.Skip(2).Take(MaxLines).ToList(), null, null, false);
            }
            else
                for (var i = 0; i < Math.Max(1, lines.Count); i += MaxLines)
                    yield return new SlideSpec(i == 0 ? t : t + " (cont.)", lines.Skip(i).Take(MaxLines).ToList(), null, notes, false);
            any = true;
        }
        foreach (var raw in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || (line.StartsWith("---") && line.All(c => c == '-'))) continue;
            var h = HeadingRx().Match(line);
            if (h.Success)
            {
                foreach (var s in Emit()) yield return s;
                title = h.Groups[1].Value.Trim();
                lines = [];
                table = [];
                notes = null;
                continue;
            }
            var n = NotesRx().Match(line);
            if (n.Success) { notes = n.Groups[2].Value.Trim(); continue; }
            if (line.StartsWith('|'))
            {
                if (TableSepRx().IsMatch(line.Trim('|').Trim())) continue;
                table.Add(line.Trim('|').Split('|').Select(c => c.Trim()).ToList());
                continue;
            }
            var b = BulletRx().Match(line);
            lines.Add(b.Success ? "• " + (b.Groups[1].Success ? b.Groups[1].Value : b.Groups[2].Value) : line.TrimStart('>').Trim());
        }
        foreach (var s in Emit()) yield return s;
        if (!any) yield return new SlideSpec(partTitle, ["(no content yet)"], null, null, false);
    }

    // ---------- slide ----------

    private static Slide BuildSlide(SlideSpec spec)
    {
        var tree = new ShapeTree(
            new NonVisualGroupShapeProperties(new NonVisualDrawingProperties { Id = 1U, Name = "" }, new NonVisualGroupShapeDrawingProperties(), new ApplicationNonVisualDrawingProperties()),
            new GroupShapeProperties(new A.TransformGroup()));
        uint id = 2;
        if (spec.Divider)
        {
            tree.Append(Rect(id++, "Band", 0, 0, W, H, Soft));
            tree.Append(Rect(id++, "Accent", 0, 2900000, 228600, 1100000, Accent));
            if (spec.Kicker is not null) tree.Append(TextBox(id++, "Kicker", 685800, 2350000, W - 1371600, 450000, [spec.Kicker.ToUpperInvariant()], 1400, Accent, bold: true));
            tree.Append(TextBox(id++, "Title", 685800, 2800000, W - 1371600, 1300000, [spec.Title], 4000, Ink, bold: true));
            var sub = spec.Lines.Where(l => l.Length > 0).ToList();
            if (sub.Count > 0) tree.Append(TextBox(id++, "Subtitle", 685800, 4150000, W - 1371600, 1000000, sub, 1800, Muted, bold: false));
        }
        else
        {
            tree.Append(Rect(id++, "Accent", 685800, 640000, 685800, 60000, Accent));
            tree.Append(TextBox(id++, "Title", 685800, 760000, W - 1371600, 900000, [spec.Title], 2800, Ink, bold: true));
            if (spec.Table is { Count: > 0 } table)
            {
                var top = 1800000L;
                if (spec.Lines.Count > 0)
                {
                    tree.Append(TextBox(id++, "Body", 685800, top, W - 1371600, 700000, spec.Lines, 1600, Ink, bold: false));
                    top += 380000L * spec.Lines.Count + 150000;
                }
                tree.Append(TableFrame(id++, 685800, top, W - 1371600, table));
            }
            else
                tree.Append(TextBox(id++, "Body", 685800, 1800000, W - 1371600, 4300000, spec.Lines, spec.Lines.Count > 5 ? 1600 : 1900, Ink, bold: false));
        }
        if (spec.Footer is not null)
            tree.Append(TextBox(id++, "Footer", 685800, H - 600000, W - 1371600, 400000, [spec.Footer], 1100, Muted, bold: false));
        return new Slide(new CommonSlideData(tree), new ColorMapOverride(new A.MasterColorMapping()));
    }

    private static GraphicFrame TableFrame(uint id, long x, long y, long cx, List<List<string>> rows)
    {
        var cols = rows.Max(r => r.Count);
        const long rowH = 420000;
        var grid = new A.TableGrid(Enumerable.Range(0, cols).Select(_ => new A.GridColumn { Width = cx / cols }));
        var tbl = new A.Table(new A.TableProperties { FirstRow = true, BandRow = true }, grid);
        for (var r = 0; r < rows.Count; r++)
        {
            var header = r == 0;
            var tr = new A.TableRow { Height = rowH };
            for (var c = 0; c < cols; c++)
            {
                var text = c < rows[r].Count ? rows[r][c].Replace("**", "") : "";
                var size = cols > 4 || text.Length > 60 ? 1200 : 1400;
                var run = new A.Run(new A.RunProperties(new A.SolidFill(new A.RgbColorModelHex { Val = header ? "FFFFFF" : Ink }), new A.LatinFont { Typeface = "Segoe UI" })
                    { Language = "en-US", FontSize = size, Bold = header, Dirty = false }, new A.Text(text));
                tr.Append(new A.TableCell(
                    new A.TextBody(new A.BodyProperties(), new A.ListStyle(), new A.Paragraph(run, new A.EndParagraphRunProperties { Language = "en-US", FontSize = size })),
                    new A.TableCellProperties(new A.SolidFill(new A.RgbColorModelHex { Val = header ? Accent : r % 2 == 0 ? Soft : "FFFFFF" })) { LeftMargin = 91440, RightMargin = 91440, TopMargin = 45720, BottomMargin = 45720 }));
            }
            tbl.Append(tr);
        }
        return new GraphicFrame(
            new NonVisualGraphicFrameProperties(new NonVisualDrawingProperties { Id = id, Name = "Table" }, new NonVisualGraphicFrameDrawingProperties(new A.GraphicFrameLocks { NoGrouping = true }), new ApplicationNonVisualDrawingProperties()),
            new Transform(new A.Offset { X = x, Y = y }, new A.Extents { Cx = cx, Cy = rowH * rows.Count }),
            new A.Graphic(new A.GraphicData(tbl) { Uri = "http://schemas.openxmlformats.org/drawingml/2006/table" }));
    }

    private static Shape Rect(uint id, string name, long x, long y, long cx, long cy, string color) => new(
        new NonVisualShapeProperties(new NonVisualDrawingProperties { Id = id, Name = name }, new NonVisualShapeDrawingProperties(), new ApplicationNonVisualDrawingProperties()),
        new ShapeProperties(
            new A.Transform2D(new A.Offset { X = x, Y = y }, new A.Extents { Cx = cx, Cy = cy }),
            new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle },
            new A.SolidFill(new A.RgbColorModelHex { Val = color }),
            new A.Outline(new A.NoFill())),
        new TextBody(new A.BodyProperties(), new A.ListStyle(), new A.Paragraph()));

    private static Shape TextBox(uint id, string name, long x, long y, long cx, long cy, IEnumerable<string> lines, int size, string color, bool bold)
    {
        var body = new TextBody(new A.BodyProperties { Wrap = A.TextWrappingValues.Square, LeftInset = 0, RightInset = 0, TopInset = 0, BottomInset = 0 }, new A.ListStyle());
        foreach (var line in lines)
        {
            var p = new A.Paragraph(new A.ParagraphProperties(new A.SpaceAfter(new A.SpacingPoints { Val = size / 3 })));
            var parts = line.Split("**");
            for (var i = 0; i < parts.Length; i++)
            {
                if (parts[i].Length == 0) continue;
                var b = bold || (i % 2 == 1 && i < parts.Length - (parts.Length % 2 == 0 ? 1 : 0));
                p.Append(new A.Run(
                    new A.RunProperties(new A.SolidFill(new A.RgbColorModelHex { Val = color }), new A.LatinFont { Typeface = "Segoe UI" }) { Language = "en-US", FontSize = size, Bold = b, Dirty = false },
                    new A.Text(parts[i])));
            }
            p.Append(new A.EndParagraphRunProperties { Language = "en-US", FontSize = size });
            body.Append(p);
        }
        if (!body.Elements<A.Paragraph>().Any()) body.Append(new A.Paragraph());
        return new Shape(
            new NonVisualShapeProperties(new NonVisualDrawingProperties { Id = id, Name = name }, new NonVisualShapeDrawingProperties(new A.ShapeLocks { NoGrouping = true }), new ApplicationNonVisualDrawingProperties()),
            new ShapeProperties(new A.Transform2D(new A.Offset { X = x, Y = y }, new A.Extents { Cx = cx, Cy = cy }), new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle }),
            body);
    }

    // ---------- master, layout, theme ----------

    private static (SlideMasterPart Master, SlideLayoutPart Layout) CreateMasterAndLayout(PresentationPart pres)
    {
        var master = pres.AddNewPart<SlideMasterPart>();
        var layout = master.AddNewPart<SlideLayoutPart>();
        layout.SlideLayout = new SlideLayout(new CommonSlideData(EmptyTree()) { Name = "Blank" }, new ColorMapOverride(new A.MasterColorMapping())) { Type = SlideLayoutValues.Blank };
        layout.AddPart(master);
        var theme = master.AddNewPart<ThemePart>();
        theme.Theme = BuildTheme();
        pres.AddPart(theme);
        master.SlideMaster = new SlideMaster(
            new CommonSlideData(new Background(new BackgroundProperties(new A.SolidFill(new A.RgbColorModelHex { Val = "FFFFFF" }), new A.EffectList())), EmptyTree()),
            new ColorMap
            {
                Background1 = A.ColorSchemeIndexValues.Light1, Text1 = A.ColorSchemeIndexValues.Dark1, Background2 = A.ColorSchemeIndexValues.Light2,
                Text2 = A.ColorSchemeIndexValues.Dark2, Accent1 = A.ColorSchemeIndexValues.Accent1, Accent2 = A.ColorSchemeIndexValues.Accent2,
                Accent3 = A.ColorSchemeIndexValues.Accent3, Accent4 = A.ColorSchemeIndexValues.Accent4, Accent5 = A.ColorSchemeIndexValues.Accent5,
                Accent6 = A.ColorSchemeIndexValues.Accent6, Hyperlink = A.ColorSchemeIndexValues.Hyperlink, FollowedHyperlink = A.ColorSchemeIndexValues.FollowedHyperlink,
            },
            new SlideLayoutIdList(new SlideLayoutId { Id = 2147483649U, RelationshipId = master.GetIdOfPart(layout) }));
        return (master, layout);
    }

    private static ShapeTree EmptyTree() => new(
        new NonVisualGroupShapeProperties(new NonVisualDrawingProperties { Id = 1U, Name = "" }, new NonVisualGroupShapeDrawingProperties(), new ApplicationNonVisualDrawingProperties()),
        new GroupShapeProperties(new A.TransformGroup()));

    private static A.Theme BuildTheme()
    {
        static A.SolidFill Fill(string hex) => new(new A.RgbColorModelHex { Val = hex });
        static A.Outline Line(int w) => new(Fill(Ink)) { Width = w };
        var colors = new A.ColorScheme(
            new A.Dark1Color(new A.RgbColorModelHex { Val = Ink }), new A.Light1Color(new A.RgbColorModelHex { Val = "FFFFFF" }),
            new A.Dark2Color(new A.RgbColorModelHex { Val = "374151" }), new A.Light2Color(new A.RgbColorModelHex { Val = Soft }),
            new A.Accent1Color(new A.RgbColorModelHex { Val = Accent }), new A.Accent2Color(new A.RgbColorModelHex { Val = "0F9F8F" }),
            new A.Accent3Color(new A.RgbColorModelHex { Val = "D97706" }), new A.Accent4Color(new A.RgbColorModelHex { Val = "DC2626" }),
            new A.Accent5Color(new A.RgbColorModelHex { Val = "2563EB" }), new A.Accent6Color(new A.RgbColorModelHex { Val = "6B7280" }),
            new A.Hyperlink(new A.RgbColorModelHex { Val = "2563EB" }), new A.FollowedHyperlinkColor(new A.RgbColorModelHex { Val = "7C3AED" }))
        { Name = "Proposal Manager" };
        var fonts = new A.FontScheme(
            new A.MajorFont(new A.LatinFont { Typeface = "Segoe UI" }, new A.EastAsianFont { Typeface = "" }, new A.ComplexScriptFont { Typeface = "" }),
            new A.MinorFont(new A.LatinFont { Typeface = "Segoe UI" }, new A.EastAsianFont { Typeface = "" }, new A.ComplexScriptFont { Typeface = "" }))
        { Name = "Proposal Manager" };
        var format = new A.FormatScheme(
            new A.FillStyleList(Fill(Accent), Fill(Soft), Fill("FFFFFF")),
            new A.LineStyleList(Line(9525), Line(19050), Line(28575)),
            new A.EffectStyleList(new A.EffectStyle(new A.EffectList()), new A.EffectStyle(new A.EffectList()), new A.EffectStyle(new A.EffectList())),
            new A.BackgroundFillStyleList(Fill("FFFFFF"), Fill(Soft), Fill(Accent)))
        { Name = "Proposal Manager" };
        return new A.Theme(new A.ThemeElements(colors, fonts, format), new A.ObjectDefaults(), new A.ExtraColorSchemeList()) { Name = "Proposal Manager" };
    }
}
