using System.Globalization;
using System.Text.RegularExpressions;
using NoClue.Api.Agents;

namespace NoClue.Api.Data;

// Section workspace F1, stream W2: what the evaluator expects of a section, the gates before approval and the score
// by criterion. Deterministic, no LLM. Contract and rules: .appdoc/workspace/README.md.

public record ExpectationsView(int SectionId, List<Expectation> Expectations, List<Gate> Gates, List<CriterionView> Criteria);

/// <param name="Origin">playbook | client | requirement | criterion | instruction</param>
/// <param name="State">done | partial | missing | decision</param>
/// <param name="Action">answer | upload | kb | decide | ai; null when done</param>
public record Expectation(string Key, string Text, string Origin, string? Ref, int Points, string State,
    List<SourceRef> Evidence, int? Paragraph, string? Action, string? QuestionId, string? ItemKey);

/// <param name="Key">must | figures | tbd | length | decisions</param>
public record Gate(string Key, string Label, bool Ok, string Value, bool Blocking);

public record CriterionView(string Id, string Text, double? WeightPct, double? AiScore, string? AiRationale, List<string> AiLosingPoints,
    int? ExpertScore, string? ExpertComment);

public static partial class Expectations
{
    public static class Origins
    {
        public const string Playbook = "playbook", Client = "client", Requirement = "requirement", Criterion = "criterion", Instruction = "instruction";
        /// <summary>W5: a decision the last Improve with AI round surfaced to the bid manager.</summary>
        public const string Ai = "ai";
    }

    public static class States
    {
        public const string Done = "done", Partial = "partial", Missing = "missing", Decision = "decision";
    }

    public static class Actions
    {
        public const string Answer = "answer", Upload = "upload", Kb = "kb", Decide = "decide", Ai = "ai";
    }

    /// <summary>An evaluation criterion the outline maps to this section: id "C1".. and the brief's criterion with its weight.</summary>
    public sealed record MappedCriterion(string Id, string Text, double? WeightPct);

    /// <param name="outline">the project's included sections (who holds the compliance matrix)</param>
    /// <param name="aiScore">W5: the latest stored AI score (fills aiScore / aiRationale / aiLosingPoints of the criteria)</param>
    /// <param name="aiDecisions">W5: decisions the last Improve with AI round surfaced to the bid manager</param>
    public static ExpectationsView Build(Section s, IReadOnlyList<Section> outline, RfpBrief? brief, OutlinePlan? plan,
        Playbook? playbook, SectionReview? review, SectionAiScore? aiScore = null, IReadOnlyList<string>? aiDecisions = null)
    {
        var paragraphs = Paragraphs.Split(s.Content);
        var openQuestions = s.Questions.Where(q => q.Status == "open").ToList();
        var decisionKeys = (playbook?.DecisionItems ?? []).ToHashSet(StringComparer.Ordinal);
        var approved = s.Status == SectionStatus.Approved || review?.Verdict == ReviewVerdict.Approve;
        var scores = (review?.Scores ?? []).ToDictionary(x => x.CriterionId, StringComparer.OrdinalIgnoreCase);
        var raw = new List<(Expectation E, double Weight)>();

        // 1. the bid manager's instructions for this part, as one expectation
        if (!string.IsNullOrWhiteSpace(s.Instructions))
        {
            var state = approved ? States.Done : s.Content.Trim().Length == 0 ? States.Missing : States.Partial;
            raw.Add((new Expectation("instr", Short(s.Instructions, 120), Origins.Instruction, s.RfpRef, 0, state, [], null,
                state == States.Done ? null : Actions.Ai, null, null), InstructionWeight));
        }

        // 2. evaluation criteria the outline maps to this part
        var criteria = CriteriaFor(s, plan, brief);
        foreach (var c in criteria)
        {
            int? score = scores.TryGetValue(c.Id, out var sc) ? sc.Score : null;
            var state = score switch
            {
                >= 4 => States.Done,
                3 => States.Partial,
                not null => States.Missing,
                null when approved => States.Done,
                null when s.Content.Trim().Length == 0 => States.Missing,
                _ => States.Partial,
            };
            var text = c.WeightPct is { } w ? $"{Short(c.Text, 90)} ({w.ToString("0.#", CultureInfo.InvariantCulture)} %)" : Short(c.Text, 90);
            raw.Add((new Expectation($"crit:{c.Id}", text, Origins.Criterion, c.Id, 0, state, [], null,
                state == States.Done ? null : Actions.Ai, null, null), CriterionWeight(c)));
        }

        // 3. checklist items: the type's (playbook) and the client's (rfp-N / user-N)
        foreach (var i in s.Items)
        {
            var client = i.Key.StartsWith(Outline.RfpItemPrefix, StringComparison.Ordinal) || i.Key.StartsWith(Outline.UserItemPrefix, StringComparison.Ordinal);
            var state = Readiness.IsDone(i.State) ? States.Done
                : decisionKeys.Contains(i.Key) ? States.Decision
                : i.State == ItemState.Drafted ? States.Partial
                : States.Missing;
            var q = openQuestions.LastOrDefault(x => x.ItemKey == i.Key);
            var reference = i.Sources.FirstOrDefault(x => x.Kind == "rfp")?.Ref ?? (client ? s.RfpRef : null);
            raw.Add((new Expectation(i.Key, Short(i.Text, 120), client ? Origins.Client : Origins.Playbook, reference, 0, state,
                i.Sources, ParagraphOfQuotes(paragraphs, i.Sources), ItemAction(i, state, q), state == States.Done ? null : q?.Id, i.Key),
                Math.Max(1, i.Weight)));
        }

        // 4. requirement rows, when this part holds the compliance matrix (DR-02)
        var holder = OwnsMatrix(s, outline);
        if (brief is not null && ComplianceCheck.Applies(brief) && holder)
        {
            var rows = new ComplianceCheck(brief, ownsMatrix: true, confirmed: false).Rows(s.Content);
            var coverageItem = s.Items.FirstOrDefault(i => ComplianceCheck.CoverageItemKeys.Contains(i.Key));
            var statusItem = s.Items.FirstOrDefault(i => ComplianceCheck.StatusItemKeys.Contains(i.Key));
            foreach (var r in brief.Requirements)
            {
                var idRx = IdRx(r.Id);
                var row = rows.GetValueOrDefault(r.Id);
                var state = row is null || row.Level is "tbd" or "empty" ? States.Missing
                    : row.RowMarked ? States.Partial         // "Full [TBD: confirm]", or a level with an open [TBD] elsewhere in the row
                    : States.Done;
                var item = state == States.Missing ? coverageItem : statusItem;
                var q = openQuestions.LastOrDefault(x => idRx.IsMatch(x.Text))
                        ?? (item is null ? null : openQuestions.LastOrDefault(x => x.ItemKey == item.Key));
                var evidence = s.Items.SelectMany(i => i.Sources)
                    .Where(x => idRx.IsMatch(x.Ref) || (x.Quote is { } qt && idRx.IsMatch(qt))).ToList();
                var level = row is null ? "no row" : row.Level is "tbd" or "empty" ? "open" : row.Level + (row.RowMarked ? " [TBD]" : "");
                var prio = string.IsNullOrWhiteSpace(r.Priority) || r.Priority == "unknown" ? "" : $" {r.Priority}";
                string? action = state switch
                {
                    States.Done => null,
                    States.Partial when row!.Marked => Actions.Decide,   // the claim in the status cell is to be confirmed
                    _ => q is not null ? Actions.Answer : state == States.Partial ? Actions.Decide : Actions.Ai,
                };
                raw.Add((new Expectation($"req:{r.Id}", $"{r.Id}{prio} · {Short(r.Text, 70)} · {level}", Origins.Requirement, r.Id, 0, state,
                    evidence, paragraphs.FirstOrDefault(p => idRx.IsMatch(p.Text))?.Index, action, state == States.Done ? null : q?.Id, item?.Key),
                    RequirementWeight(r.Priority)));
            }
        }

        // 5. decisions Improve with AI surfaced to the bid manager (W5): open until the section is approved
        if (!approved)
            foreach (var (d, n) in (aiDecisions ?? []).Select((d, n) => (d, n)))
                raw.Add((new Expectation($"ai-decision:{n + 1}", Short(d, 120), Origins.Ai, null, 0, States.Decision, [], null, Actions.Decide, null, null),
                    AiDecisionWeight));

        var points = Normalise(raw.Select(x => x.Weight).ToList());
        var expectations = raw.Select((x, n) => x.E with { Points = points[n] }).ToList();
        var gates = Gates(s, outline, brief, holder, expectations);
        var views = criteria.Select(c =>
        {
            var sc = scores.GetValueOrDefault(c.Id);
            // the judge's 0–5 for this criterion (W5); null when it found the criterion not applicable to this part
            var ai = aiScore?.PerCriterion.FirstOrDefault(v => string.Equals(v.CriterionId, c.Id, StringComparison.OrdinalIgnoreCase));
            return new CriterionView(c.Id, c.Text, c.WeightPct, ai is { Applicable: true } ? ai.Score : null,
                ai is null || string.IsNullOrWhiteSpace(ai.Rationale) ? null : ai.Rationale, ai?.WhereWeLosePoints ?? [], sc?.Score, sc?.Comment);
        }).ToList();
        return new ExpectationsView(s.Id, expectations, gates, views);
    }

    // ---------- points ----------

    public const double InstructionWeight = 2;

    /// <summary>W5: a decision surfaced by Improve with AI weighs like a plain checklist item.</summary>
    public const double AiDecisionWeight = 1;

    /// <summary>MUST 1, SHOULD 0.5, COULD / other 0.25 (a requirement row is one line of a long matrix).</summary>
    public static double RequirementWeight(string? priority) => priority?.ToUpperInvariant() switch
    {
        "MUST" => 1,
        "SHOULD" => 0.5,
        _ => 0.25,
    };

    /// <summary>The criterion's weight per 10 % (25 % → 2.5, like a mandatory item), at least 0.5; 1 without a weight. Not divided
    /// by the number of parts covering it: within the section the evaluator scores the criterion in full.</summary>
    public static double CriterionWeight(MappedCriterion c) => c.WeightPct is { } w && w > 0 ? Math.Max(0.5, w / 10.0) : 1;

    /// <summary>Raw weights → integer points summing to 100 (largest remainder).</summary>
    public static List<int> Normalise(List<double> weights)
    {
        var total = weights.Sum();
        if (weights.Count == 0 || total <= 0) return weights.Select(_ => 0).ToList();
        var exact = weights.Select(w => 100.0 * w / total).ToList();
        var result = exact.Select(x => (int)Math.Floor(x)).ToList();
        var rest = 100 - result.Sum();
        foreach (var n in exact.Select((x, n) => (frac: x - Math.Floor(x), n)).OrderByDescending(x => x.frac).ThenBy(x => x.n).Take(rest).Select(x => x.n))
            result[n]++;
        return result;
    }

    // ---------- gates ----------

    public static List<Gate> Gates(Section s, IReadOnlyList<Section> outline, RfpBrief? brief, bool holder, List<Expectation> expectations)
    {
        var gates = new List<Gate>();

        // must: MUST requirements answered (a row with a stated level); blocking for the matrix holder
        if (brief is null || !ComplianceCheck.Applies(brief))
            gates.Add(new Gate("must", "MUST requirements", true, "–", false));
        else if (!holder)
        {
            var at = outline.FirstOrDefault(x => OwnsMatrix(x, outline));
            gates.Add(new Gate("must", "MUST requirements", true, at is null ? "no matrix holder" : $"in {at.Title}", false));
        }
        else
        {
            var sum = new ComplianceCheck(brief, ownsMatrix: true, confirmed: false).Summarize(s.Content);
            gates.Add(sum.MustTotal > 0
                ? new Gate("must", "MUST requirements", sum.MustAnswered == sum.MustTotal, $"{sum.MustAnswered} / {sum.MustTotal}", true)
                : new Gate("must", "Requirements", sum.Answered == sum.Total, $"{sum.Answered} / {sum.Total}", true));
        }

        // figures: unverified figures marked by the figure check; blocking
        var all = TbdRx().Matches(s.Content).Count;
        var figures = FigureTbdRx().Matches(s.Content).Count;
        gates.Add(new Gate("figures", "Unverified figures", figures == 0, figures.ToString(CultureInfo.InvariantCulture), true));

        // tbd: other placeholders; not blocking
        var tbd = all - figures;
        gates.Add(new Gate("tbd", "Open placeholders", tbd == 0, tbd.ToString(CultureInfo.InvariantCulture), false));

        // length: Budget.Check, blocking only when over
        var b = Budget.Check(s);
        var value = b.Form == OutputForm.Slides
            ? b.MaxSlides is { } mx ? $"{b.Slides ?? 0} / {mx} slides" : $"{b.Slides ?? 0} slides"
            : b.BudgetPages is { } bp
                ? string.Create(CultureInfo.InvariantCulture, $"{b.Pages ?? 0:0.#} / {bp} p.")
                : string.Create(CultureInfo.InvariantCulture, $"~{b.Pages ?? 0:0.#} p.");
        gates.Add(new Gate("length", "Length", !b.Over, value, b.Over));

        // decisions: open decision items of the playbook; not blocking
        var decisions = expectations.Count(e => e.State == States.Decision);
        gates.Add(new Gate("decisions", "Open decisions", decisions == 0, decisions.ToString(CultureInfo.InvariantCulture), false));
        return gates;
    }

    // ---------- helpers ----------

    public static bool OwnsMatrix(Section s, IEnumerable<Section> outline) => AnalysisRunner.OwnsComplianceMatrix(s, outline);

    /// <summary>Criteria of the outline plan's entry for this section (<c>CoversCriteria</c> "C1".. → the brief's evaluation criteria).</summary>
    public static List<MappedCriterion> CriteriaFor(Section s, OutlinePlan? plan, RfpBrief? brief)
    {
        if (plan is null) return [];
        var planned = plan.Sections.FirstOrDefault(p => p.SectionId == s.Id)
                      ?? (s.ConfigKey == Outline.CustomKey ? null : plan.Sections.FirstOrDefault(p => p.Type == s.ConfigKey));
        if (planned is null) return [];
        var list = new List<MappedCriterion>();
        foreach (var id in planned.CoversCriteria.Select(x => x.Trim().ToUpperInvariant()).Distinct())
        {
            BriefCriterion? c = null;
            if (id.Length > 1 && id[0] == 'C' && int.TryParse(id[1..], out var n) && brief is not null && n >= 1 && n <= brief.EvaluationCriteria.Count)
                c = brief.EvaluationCriteria[n - 1];
            list.Add(new MappedCriterion(id, c?.Criterion ?? id, c?.WeightPct));
        }
        return list;
    }

    /// <summary>
    /// Next step for an open item: an open question → answer; evidence that is a document of the bid (certificate, CV,
    /// form, signed letter, price sheet …) → upload; something the knowledge base holds (reference, past project,
    /// method) → kb; a decision item → decide; structure / style → ai; otherwise ai (a re-draft asks what it lacks).
    /// </summary>
    public static string? ItemAction(SectionItem i, string state, SectionQuestion? openQuestion)
    {
        if (state == States.Done) return null;
        if (state == States.Decision) return Actions.Decide;
        if (openQuestion is not null) return Actions.Answer;
        var text = $"{i.Text} {i.Note}";
        if (MaterialRx().IsMatch(text)) return Actions.Upload;
        if (KbRx().IsMatch(text)) return Actions.Kb;
        return Actions.Ai;
    }

    /// <summary>The paragraph holding one of the quotes (whitespace and markdown emphasis ignored), else null.</summary>
    public static int? ParagraphOfQuotes(List<ContentParagraph> paragraphs, IEnumerable<SourceRef> sources)
    {
        if (paragraphs.Count == 0) return null;
        var plain = paragraphs.Select(p => Plain(p.Text)).ToList();
        foreach (var quote in sources.Select(x => x.Quote).Where(x => !string.IsNullOrWhiteSpace(x)))
        {
            var q = Plain(quote!);
            if (q.Length < 12) continue;
            if (q.Length > 80) q = q[..80];
            for (var n = 0; n < plain.Count; n++)
                if (plain[n].Contains(q, StringComparison.OrdinalIgnoreCase)) return paragraphs[n].Index;
        }
        return null;
    }

    private static string Plain(string s) => SpaceRx().Replace(s.Replace("*", "").Replace("_", " ").Replace("`", ""), " ").Trim();

    private static string Short(string s, int max)
    {
        var t = SpaceRx().Replace(s, " ").Trim();
        return t.Length <= max ? t : t[..(max - 1)].TrimEnd() + "…";
    }

    private static Regex IdRx(string id) => new($@"(?<![\w.\-/]){Regex.Escape(id)}(?![\w\-/]|\.\d)", RegexOptions.CultureInvariant);

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpaceRx();

    [GeneratedRegex(@"\[TBD[^\]]*\]", RegexOptions.IgnoreCase)]
    private static partial Regex TbdRx();

    /// <summary>The figure check's marker (FactCheck / PatchFigures): English and Czech.</summary>
    [GeneratedRegex(@"\[TBD:\s*(verify source|ověřit zdroj)\s*\]", RegexOptions.IgnoreCase)]
    private static partial Regex FigureTbdRx();

    [GeneratedRegex(@"(?i)(certific|\bcv\b|\bcvs\b|curricul|résumé|\bresume|signed|signature|\bform\b|declaration|affidavit|insurance|extract from|price sheet|pricing sheet|price form|bank guarantee|power of attorney|attachment|Nachweis|Zertifikat|Lebenslauf|Formular|Erklärung|Bescheinigung|osvědčen|certifikát|životopis|prohlášení|formulář|výpis|doklad|plná moc)")]
    private static partial Regex MaterialRx();

    [GeneratedRegex(@"(?i)(reference|case stud|past project|similar project|comparable project|track record|experience|methodolog|\bmethod|best practice|Referenz|Erfahrung|Methodik|referenc|zkušenost|metodik)")]
    private static partial Regex KbRx();
}
