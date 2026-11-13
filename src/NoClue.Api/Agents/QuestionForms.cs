using System.Text.Json;
using System.Text.RegularExpressions;
using NoClue.Api.Data;

namespace NoClue.Api.Agents;

/// <summary>
/// Closed-form questions (W3): kind, options, suggestion with its source, unit, points. Shared by the drafter and the
/// answer reviewer. Everything here is deterministic: the model proposes the form, the engine validates it, drops
/// suggestions whose figures no source backs, computes the points, merges duplicates and caps the number per draft.
/// </summary>
public static partial class QuestionForms
{
    /// <summary>At most this many open questions per section from one draft (the most important by points).</summary>
    public const int MaxOpenPerDraft = 5;

    /// <summary>JSON-schema properties of the form (without text / itemKey).</summary>
    public const string FormProperties = """
"kind":{"type":"string","enum":["confirm","choice","number","upload","text"],"description":"how the expert answers: confirm your suggestion, pick an option, enter a number, upload a document, or free text"},
"options":{"type":"array","items":{"type":"string"},"description":"choice only: 2-5 short, mutually exclusive options"},
"suggestion":{"type":"string","description":"your proposed answer: required for confirm; for choice one of the options; for number the value"},
"suggestionSource":{"type":"object","description":"required when the suggestion contains a number, amount, percentage, date or requirement ID: a source containing it","properties":{
  "kind":{"type":"string","enum":["rfp","material","kb_document","kb_project","expert"]},
  "ref":{"type":"string"},"quote":{"type":"string","description":"verbatim (rfp, material, expert)"}},"required":["kind","ref"]},
"unit":{"type":"string","description":"number only, e.g. %, EUR / month, MD, days"}
""";

    /// <summary>Prompt rules for agents that ask questions.</summary>
    public const string PromptRules = """
Question form (the expert answers with one click where possible; ask ONE fact or decision per question, never "A, B, C and D?"):
- "confirm": you have a concrete proposal the expert only confirms or corrects; put it in suggestion (required), phrase the
  question so that "yes" means the suggestion, e.g. "Do we commit to the availability the RFP asks for?" + suggestion
  "<the RFP's figure> (<requirement ID>)" with the RFP quote as suggestionSource.
- "choice": the answer is one of 2-5 mutually exclusive options (options), e.g. payment terms "our standard" / "the client's terms with
  an uplift" / "the client's terms as asked"; suggestion = the option you recommend, if any.
- "number": one value (unit: "%", "EUR / month", "MD", "days"); suggestion = the value only when a source gives it.
- "upload": the answer is a document (price sheet, effort estimate, CV, certificate, signed declaration, reference letter).
- "text": only when none of the above fits.
Suggestions: a suggestion that contains a number, amount, percentage, date or requirement ID needs suggestionSource
(rfp / material / expert with a verbatim quote containing the figure, or a kb_document / kb_project ref whose text contains it).
The engine drops a suggestion whose figure is not in its source. Never invent a suggestion; leave it out instead.
Ask only what only our expert knows (a decision, a commitment, a figure of ours, a name, a document), never what the RFP or the
knowledge base already says. The engine keeps at most 5 open questions per section, ranked by impact; duplicates are merged.
""";

    /// <summary>Reads and validates the form of one question. Notes say what was changed (for the trace / the correction round).</summary>
    public sealed class Reader(KnowledgeContext ctx, GroundingCheck grounding, List<DateOnly> dates)
    {
        public List<string> Notes { get; } = [];
        /// <summary>Suggestions dropped because their figure has no (valid) source.</summary>
        public List<string> Dropped { get; } = [];

        public void Apply(JsonElement el, SectionQuestion q)
        {
            var label = EventWriter.Trim(q.Text, 60);
            var kind = AgentLoop.Str(el, "kind").Trim().ToLowerInvariant();
            if (!QuestionKind.All.Contains(kind))
            {
                if (kind.Length > 0) Notes.Add($"question \"{label}\": unknown kind '{kind}', asked as text");
                kind = QuestionKind.Text;
            }
            var options = new List<string>();
            if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty("options", out var ops) && ops.ValueKind == JsonValueKind.Array)
                foreach (var o in ops.EnumerateArray())
                    if (o.ValueKind == JsonValueKind.String && o.GetString()!.Trim() is { Length: > 0 } t && !options.Contains(t, StringComparer.OrdinalIgnoreCase))
                        options.Add(t);
            if (kind == QuestionKind.Choice && options.Count < 2)
            {
                Notes.Add($"question \"{label}\": choice needs 2-5 options, asked as text");
                kind = QuestionKind.Text;
            }
            if (kind == QuestionKind.Choice && options.Count > 5)
            {
                Notes.Add($"question \"{label}\": {options.Count} options, kept the first 5");
                options = options.Take(5).ToList();
            }
            var suggestion = AgentLoop.Str(el, "suggestion").Trim();
            string? sugg = suggestion.Length == 0 || kind is QuestionKind.Text or QuestionKind.Upload ? null : suggestion;
            if (kind == QuestionKind.Choice && sugg is not null)
            {
                var match = options.FirstOrDefault(o => o.Equals(sugg, StringComparison.OrdinalIgnoreCase));
                if (match is null) Notes.Add($"question \"{label}\": suggestion \"{EventWriter.Trim(sugg, 40)}\" is not one of the options, left out");
                sugg = match;
            }
            if (kind == QuestionKind.Number && sugg is not null && !sugg.Any(char.IsDigit)) sugg = null;

            SourceRef? source = null;
            if (sugg is not null)
            {
                string? sourceError = null;
                if (el.TryGetProperty("suggestionSource", out var se) && se.ValueKind == JsonValueKind.Object)
                {
                    var (src, err) = grounding.CheckSource(se);
                    source = src;
                    sourceError = err;
                }
                var figures = new FactCheck([], []).Check(sugg);   // does the suggestion state a figure at all?
                if (figures.Count > 0)
                {
                    string? reason = null;
                    if (source is null) reason = sourceError is null ? "no suggestionSource" : $"source rejected: {sourceError}";
                    else
                    {
                        var notInSource = new FactCheck([SourceText(source)], dates).Check(sugg);
                        if (notInSource.Count > 0) reason = $"{FactCheck.Describe(notInSource)} not in the cited {source.Ref}";
                    }
                    if (reason is not null)
                    {
                        Dropped.Add($"\"{label}\": suggestion \"{EventWriter.Trim(sugg, 60)}\" dropped ({reason})");
                        sugg = null;
                        source = null;
                    }
                }
                else if (source is null && sourceError is not null)
                    Notes.Add($"question \"{label}\": suggestion source ignored ({sourceError})");
            }
            if (kind == QuestionKind.Confirm && sugg is null)
            {
                Notes.Add($"question \"{label}\": confirm without a (sourced) suggestion, asked as text");
                kind = QuestionKind.Text;
            }
            var unit = AgentLoop.Str(el, "unit").Trim();

            q.Kind = kind;
            q.Options = kind == QuestionKind.Choice ? options : [];
            q.Suggestion = sugg;
            q.SuggestionSource = sugg is null ? null : source;
            q.Unit = kind == QuestionKind.Number && unit.Length > 0 ? EventWriter.Trim(unit, 30) : null;
        }

        /// <summary>Text of a validated source: what a figure in the suggestion must occur in.</summary>
        private string SourceText(SourceRef s)
        {
            int? Id() => int.TryParse(s.Ref[(s.Ref.LastIndexOf(':') + 1)..], out var id) ? id : null;
            return s.Kind switch
            {
                "kb_document" => ctx.Documents.FirstOrDefault(d => d.Id == Id()) is { } d ? d.Title + "\n" + d.Content : "",
                "kb_project" => ctx.KbProjects.FirstOrDefault(p => p.Id == Id()) is { } p ? $"{p.Name} {p.Customer} {p.Year}\n{p.Summary}\n{p.Outcome}" : "",
                "expert" when s.Quote is null => ctx.Experts.FirstOrDefault(e => e.Id == Id()) is { } e ? $"{e.Name} {e.AllocationPct} %\n{e.Bio}" : "",
                _ => s.Quote ?? "",
            };
        }
    }

    // ---------- points ----------

    /// <summary>
    /// Impact of a question, deterministic: the share (in %) of the checklist weight of the item it closes (what the
    /// readiness gains), scaled by the weight of the evaluation criteria this section covers (×(1 + weight/100)), plus 10
    /// per MUST requirement of the brief the question or its suggestion names (max 20). Capped at 100.
    /// </summary>
    public static int Points(SectionQuestion q, IReadOnlyList<SectionItem> items, RfpBrief? brief, double criteriaWeightPct)
    {
        var total = items.Sum(i => Math.Max(1, i.Weight));
        var item = q.ItemKey is null ? null : items.FirstOrDefault(i => i.Key == q.ItemKey);
        var share = item is null || total == 0 ? 0.0 : 100.0 * Math.Max(1, item.Weight) / total;
        var text = q.Text + " " + q.Suggestion;
        var must = brief?.Requirements.Count(r => r.Priority == "MUST" && Regex.IsMatch(text, $@"\b{Regex.Escape(r.Id)}\b")) ?? 0;
        var pts = share * (1 + Math.Clamp(criteriaWeightPct, 0, 100) / 100) + 10 * Math.Min(2, must);
        return (int)Math.Clamp(Math.Round(pts), 0, 100);
    }

    /// <summary>Sum of the weights of the evaluation criteria the outline maps to this section (0 without a plan).</summary>
    public static double CriteriaWeight(Project p, int sectionId, RfpBrief? brief)
    {
        if (brief is null || OutlinePlan.FromJson(p.OutlinePlan) is not { } plan) return 0;
        var ids = plan.Sections.Where(s => s.SectionId == sectionId).SelectMany(s => s.CoversCriteria).Distinct().ToList();
        double sum = 0;
        for (var i = 0; i < brief.EvaluationCriteria.Count; i++)
            if (ids.Contains($"C{i + 1}")) sum += brief.EvaluationCriteria[i].WeightPct ?? 0;
        return sum;
    }

    // ---------- duplicates and the cap ----------

    private static HashSet<string> Words(string s)
        => WordRx().Matches(KnowledgeSearch.Fold(s)).Select(m => m.Value).Where(w => w.Length >= 3).ToHashSet();

    /// <summary>Same item (or none) and nearly the same words: one of them is enough.</summary>
    public static bool Duplicate(SectionQuestion a, SectionQuestion b)
    {
        if (a.ItemKey is not null && b.ItemKey is not null && a.ItemKey != b.ItemKey) return false;
        var wa = Words(a.Text);
        var wb = Words(b.Text);
        if (wa.Count == 0 || wb.Count == 0) return KnowledgeSearch.Fold(a.Text.Trim()) == KnowledgeSearch.Fold(b.Text.Trim());
        var inter = wa.Count(wb.Contains);
        return (double)inter / (wa.Count + wb.Count - inter) >= 0.6;
    }

    /// <summary>
    /// Merges duplicates (the closed form / higher points wins), orders by points (questions on missing items first on a
    /// tie) and keeps at most <see cref="MaxOpenPerDraft"/>. Returns the kept list plus what was merged and left out.
    /// </summary>
    public static (List<SectionQuestion> Kept, List<SectionQuestion> Merged, List<SectionQuestion> LeftOut) Limit(
        List<SectionQuestion> questions, IReadOnlyList<SectionItem> items, int max = MaxOpenPerDraft)
    {
        bool OnMissing(SectionQuestion q) => q.ItemKey is not null && items.Any(i => i.Key == q.ItemKey && i.State == ItemState.Missing);
        var ranked = questions.Select((q, i) => (q, i))
            .OrderByDescending(x => x.q.Points).ThenByDescending(x => OnMissing(x.q)).ThenByDescending(x => x.q.Kind != QuestionKind.Text).ThenBy(x => x.i)
            .Select(x => x.q).ToList();
        var kept = new List<SectionQuestion>();
        var merged = new List<SectionQuestion>();
        foreach (var q in ranked)
        {
            if (kept.Any(k => Duplicate(k, q))) { merged.Add(q); continue; }
            kept.Add(q);
        }
        var leftOut = kept.Skip(max).ToList();
        return (kept.Take(max).ToList(), merged, leftOut);
    }

    /// <summary>One line for the trace: kinds and points of the kept questions.</summary>
    public static string Describe(IEnumerable<SectionQuestion> qs)
        => string.Join(", ", qs.GroupBy(q => q.Kind).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}"));

    // ---------- answers ----------

    [GeneratedRegex(@"^\W*(yes|y|ok|okay|confirm(ed)?|correct|agreed|ano|jo|souhlas[ií]m?|potvrzuji|potvrzeno|ja|tak|zgoda)\W*$", RegexOptions.IgnoreCase)]
    private static partial Regex YesRx();

    [GeneratedRegex(@"^\s*uploaded\s*:\s*(.+?)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex UploadRx();

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex WordRx();

    /// <summary>What the answer states: a bare "yes" to a confirm question states the suggestion.</summary>
    public static string Statement(SectionQuestion q)
        => q.Answer is { } a && q.Kind == QuestionKind.Confirm && q.Suggestion is not null && YesRx().IsMatch(a) ? q.Suggestion : q.Answer ?? "";

    /// <summary>The file name of an "uploaded: &lt;file&gt;" answer, or null.</summary>
    public static string? UploadedFile(string? answer)
        => answer is not null && UploadRx().Match(answer) is { Success: true } m ? m.Groups[1].Value.Trim().Trim('"', '\'') : null;

    /// <summary>The section material an "uploaded: &lt;file&gt;" answer refers to (newest with that name), or null.</summary>
    public static ProjectFile? UploadedMaterial(KnowledgeContext ctx, int sectionId, string fileName)
    {
        var mats = ctx.Materials.Where(m => m.SectionId == sectionId).OrderByDescending(m => m.Id).ToList();
        return mats.FirstOrDefault(m => m.FileName.Equals(fileName, StringComparison.OrdinalIgnoreCase))
               ?? mats.FirstOrDefault(m => m.FileName.Contains(fileName, StringComparison.OrdinalIgnoreCase) || fileName.Contains(m.FileName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>How the question was asked, for prompts ("confirm · suggestion …").</summary>
    public static string FormLine(SectionQuestion q) => q.Kind switch
    {
        QuestionKind.Confirm => $"confirm · suggestion \"{q.Suggestion}\"{(q.SuggestionSource is { } s ? $" (source {s.Ref})" : "")}",
        QuestionKind.Choice => $"choice · options {string.Join(" | ", q.Options.Select(o => $"\"{o}\""))}{(q.Suggestion is null ? "" : $" · suggested \"{q.Suggestion}\"")}",
        QuestionKind.Number => $"number{(q.Unit is null ? "" : $" in {q.Unit}")}{(q.Suggestion is null ? "" : $" · suggested {q.Suggestion}")}{(q.SuggestionSource is { } s2 ? $" (source {s2.Ref})" : "")}",
        QuestionKind.Upload => "upload (the expert uploads a document)",
        _ => "text",
    };
}
