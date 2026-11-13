using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using NoClue.Api.Agents;
using NoClue.Api.Data;
using NoClue.Api.Documents;

namespace NoClue.Api.Eval;

/// <summary>Deterministic scores of the eval loop (no LLM): proposal snapshot, figures without a source, outline coverage.</summary>
public static partial class EvalScorer
{
    [GeneratedRegex(@"\[TBD")] private static partial Regex TbdRx();
    [GeneratedRegex(@"\[TBD: (verify source|ověřit zdroj)\]")] private static partial Regex FlaggedRx();

    /// <summary>Minimum size of an unrequested part that counts against the outline (OUT-08: "nothing unrequested of size").</summary>
    public const int SizeWords = 150;
    public const int SizeSlides = 3;

    public static Snapshot Snapshot(List<Section> included, KnowledgeContext ctx, IEnumerable<string> expertAnswers)
    {
        var items = included.SelectMany(s => s.Items).ToList();
        var corpus = new List<string>();
        corpus.AddRange(ctx.RfpFiles.Select(f => f.Text));
        corpus.AddRange(ctx.Materials.Select(f => f.Text));
        corpus.AddRange(ctx.Documents.Select(d => d.Title + "\n" + d.Content));
        corpus.AddRange(ctx.KbProjects.Select(p => $"{p.Name} {p.Customer} {p.Year}\n{p.Summary}\n{p.Outcome}"));
        corpus.AddRange(ctx.Experts.Select(e => $"{e.Name} {e.AllocationPct} % {100 - e.AllocationPct} %\n{e.Bio}"));
        corpus.AddRange(expertAnswers);
        var dates = new List<DateOnly> { DateOnly.FromDateTime(DateTime.UtcNow) };
        if (ctx.Project.Deadline is { } dl) dates.Add(dl);
        dates.AddRange(ctx.Documents.Select(x => x.ValidUntil).OfType<DateOnly>());
        var facts = new FactCheck(corpus, dates);

        var unsourced = 0;
        var examples = new List<string>();
        foreach (var s in included)
        {
            var found = facts.Check(s.Content);
            unsourced += found.Count;
            if (found.Count > 0 && examples.Count < 12)
                examples.Add($"{s.Title}: {string.Join(", ", found.Take(3).Select(f => f.Text))}{(found.Count > 3 ? $" (+{found.Count - 3})" : "")}");
        }
        var words = included.Where(s => s.OutputForm == OutputForm.Document).Sum(s => Budget.Words(s.Content));
        return new Snapshot
        {
            Sections = included.Count,
            ReadinessAvg = included.Count == 0 ? 0 : (int)Math.Round(included.Average(s => s.ReadinessPct)),
            ItemsMissing = items.Count(i => i.State == ItemState.Missing),
            ItemsDrafted = items.Count(i => i.State == ItemState.Drafted),
            ItemsSourced = items.Count(i => i.State == ItemState.Sourced),
            ItemsApproved = items.Count(i => i.State == ItemState.Approved),
            OpenQuestions = included.Sum(s => s.Questions.Count(q => q.Status == "open")),
            TbdMarkers = included.Sum(s => TbdRx().Count(s.Content)),
            FlaggedFigures = included.Sum(s => FlaggedRx().Count(s.Content)),
            UnsourcedFigures = unsourced,
            UnsourcedExamples = examples,
            Words = included.Sum(s => Budget.Words(s.Content)),
            Pages = Math.Round(words / (double)Budget.WordsPerPage, 1),
            FailedSections = included.Count(s => s.Status == SectionStatus.Failed),
        };
    }

    /// <summary>
    /// OUT-08: requested parts covered by an included section (by type or a title word), and included parts nobody asked
    /// for that have size. Without requested parts in the case, the outline agent's own list is used (self-reported).
    /// </summary>
    public static OutlineScore Outline(EvalCase c, Project project, List<Section> all, OutlinePlan? plan)
    {
        var included = all.Where(s => s.Included).OrderBy(s => s.Order).ToList();
        var score = new OutlineScore
        {
            Status = project.OutlineStatus,
            Included = included.Count,
            Parts = included.Select(s => $"{s.Number} {s.Title} [{s.ConfigKey}{(s.OutputForm == OutputForm.Slides ? ", slides" : "")}]").ToList(),
            OverBudget = included.Count(s => Budget.Check(s).Over),
        };
        var matched = new HashSet<int>();
        if (c.RequestedParts.Count > 0)
        {
            score.Requested = c.RequestedParts.Count;
            foreach (var rp in c.RequestedParts)
            {
                var hits = included.Where(s => rp.Types.Contains(s.ConfigKey, StringComparer.OrdinalIgnoreCase)
                    || rp.TitleAny.Any(w => Fold(s.Title).Contains(Fold(w)))).ToList();
                if (hits.Count > 0) score.Covered++;
                else score.Missing.Add(rp.Part);
                matched.UnionWith(hits.Select(h => h.Id));
            }
        }
        else if (plan is not null)
        {
            score.SelfReported = true;
            score.Requested = plan.RequestedParts.Count;
            foreach (var rp in plan.RequestedParts)
            {
                if (rp.SectionId is { } id && included.Any(s => s.Id == id)) { score.Covered++; matched.Add(id); }
                else score.Missing.Add(rp.Part + (rp.Note is null ? "" : $" ({rp.Note})"));
            }
        }
        score.CoveragePct = score.Requested == 0 ? 100 : (int)Math.Round(100.0 * score.Covered / score.Requested);

        foreach (var s in included.Where(s => !matched.Contains(s.Id) && !c.OptionalTypes.Contains(s.ConfigKey, StringComparer.OrdinalIgnoreCase)))
        {
            var slides = s.OutputForm == OutputForm.Slides ? PptxExport.CountSlides(s.Content) : 0;
            var words = Budget.Words(s.Content);
            var ofSize = s.OutputForm == OutputForm.Slides ? slides >= SizeSlides : words >= SizeWords;
            if (ofSize) score.UnrequestedOfSize++;
            var size = s.OutputForm == OutputForm.Slides ? $"{slides} slides" : string.Create(CultureInfo.InvariantCulture, $"~{Budget.Pages(s.Content):0.#} p.");
            score.Unrequested.Add($"{s.Title} [{s.ConfigKey}] {size}{(ofSize ? "" : " (small)")}");
        }
        return score;
    }

    /// <summary>The proposal as one markdown text, parts in outline order (what the judge reads and the report stores).</summary>
    public static string ProposalMarkdown(Project p, List<Section> included)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# {p.Name} — {p.Customer}");
        foreach (var s in included.OrderBy(x => x.Order))
        {
            sb.AppendLine();
            sb.AppendLine($"## {(s.Number is "" or "–" ? "" : s.Number + " ")}{s.Title}{(s.OutputForm == OutputForm.Slides ? " (slides)" : "")}");
            sb.AppendLine();
            sb.AppendLine(s.Content.Length == 0 ? "(empty)" : s.Content.Trim());
        }
        return sb.ToString();
    }

    private static string Fold(string s) => KnowledgeSearch.Fold(s);
}
