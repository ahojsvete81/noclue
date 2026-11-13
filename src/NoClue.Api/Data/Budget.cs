using System.Globalization;
using System.Text.RegularExpressions;
using NoClue.Api.Documents;

namespace NoClue.Api.Data;

/// <summary>Size of a part against its length budget (pages for documents, time slot for slides). Deterministic estimate.</summary>
public sealed record BudgetCheck(string Form, double? Pages, int? Slides, int? BudgetPages, int? BudgetMinutes, int? MaxSlides, bool Over, string? Message);

public static partial class Budget
{
    /// <summary>Words per page of a proposal page with headings, lists and tables (A4, 11 pt).</summary>
    public const int WordsPerPage = 400;
    /// <summary>Presentation pace: at most one content slide per this many minutes of the slot.</summary>
    public const double MinutesPerSlide = 2;

    [GeneratedRegex(@"[\p{L}\p{N}][\p{L}\p{N}'’.,%-]*")] private static partial Regex WordRx();

    public static int Words(string? markdown) => string.IsNullOrWhiteSpace(markdown) ? 0 : WordRx().Count(markdown);

    public static double Pages(string? markdown) => Math.Round(Words(markdown) / (double)WordsPerPage, 1);

    public static int MaxSlides(int minutes) => Math.Max(1, (int)Math.Floor(minutes / MinutesPerSlide));

    /// <summary>"max 2 p." / "30 min" for prompts and labels; null without a budget.</summary>
    public static string? Label(Section s) =>
        s.OutputForm == OutputForm.Slides
            ? s.BudgetMinutes is { } m ? $"{m} min" : null
            : s.BudgetPages is { } p ? $"max {p} p." : null;

    public static BudgetCheck Check(Section s)
    {
        if (s.OutputForm == OutputForm.Slides)
        {
            int? slides = s.Content.Length > 0 ? PptxExport.CountSlides(s.Content) : null;
            int? max = s.BudgetMinutes is { } m ? MaxSlides(m) : null;
            var over = slides is { } n && max is { } mx && n > mx;
            return new BudgetCheck(s.OutputForm, null, slides, null, s.BudgetMinutes, max, over,
                over ? $"{slides} slides for a {s.BudgetMinutes}-minute slot (max ~{max})" : null);
        }
        double? pages = s.Content.Length > 0 ? Pages(s.Content) : null;
        var overPages = pages is { } pg && s.BudgetPages is { } bp && pg > bp + 0.25;
        return new BudgetCheck(s.OutputForm, pages, null, s.BudgetPages, null, null, overPages,
            overPages ? string.Create(CultureInfo.InvariantCulture, $"~{pages:0.#} pages, budget {s.BudgetPages}") : null);
    }

    /// <summary>Estimated pages of the written proposal (document parts only).</summary>
    public static double DocumentPages(IEnumerable<Section> included) =>
        Math.Round(included.Where(s => s.OutputForm == OutputForm.Document).Sum(s => Words(s.Content)) / (double)WordsPerPage, 1);

    /// <summary>The instruction line for the drafter, null without a budget.</summary>
    public static string? DrafterLine(Section s) =>
        s.OutputForm == OutputForm.Slides
            ? s.BudgetMinutes is { } m ? $"TIME SLOT: {m} minutes → at most {MaxSlides(m)} content slides (the deck must fit the slot)." : null
            : s.BudgetPages is { } p ? $"LENGTH BUDGET: at most {p} page{(p > 1 ? "s" : "")} (≈ {p * WordsPerPage} words incl. tables); the client's limit, do not exceed it." : null;
}
