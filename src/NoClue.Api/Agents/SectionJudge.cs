using System.Text;
using System.Text.Json;
using NoClue.Api.Data;

namespace NoClue.Api.Agents;

/// <summary>An evaluation criterion of the client (C1..Cn in brief order, or given by an eval case).</summary>
public sealed record JudgeCriterion(string Id, string Criterion, double? WeightPct);

public sealed class CriterionVerdict
{
    public string CriterionId { get; set; } = "";
    public string Criterion { get; set; } = "";
    public double? WeightPct { get; set; }
    /// <summary>False when this part does not contribute to the criterion (it is then left out of the section's overall).</summary>
    public bool Applicable { get; set; } = true;
    /// <summary>0-5 as the client's evaluator would score this part for the criterion.</summary>
    public int Score { get; set; }
    public string Rationale { get; set; } = "";
    public List<string> WhereWeLosePoints { get; set; } = [];
}

public sealed class JudgeFinding
{
    public string Text { get; set; } = "";
    /// <summary>style | missing-fact | decision | compliance</summary>
    public string Kind { get; set; } = "";
    /// <summary>Verbatim passage of the section the finding is about (dropped when not verbatim).</summary>
    public string? Quote { get; set; }
}

public sealed class SectionScore
{
    public int SectionId { get; set; }
    public string Title { get; set; } = "";
    /// <summary>0-100: weighted average of the applicable criteria (score / 5); null when no criterion applies to this part.</summary>
    public int? Overall { get; set; }
    public List<CriterionVerdict> PerCriterion { get; set; } = [];
    public List<JudgeFinding> Findings { get; set; } = [];
    /// <summary>Criterion ids the outline maps to this part (the hint the judge got).</summary>
    public List<string> Covered { get; set; } = [];
}

/// <summary>Project-level aggregate: per criterion the mean over the parts the outline maps to it (else all parts that contribute), weighted to 0-100.</summary>
public sealed class ProposalScore
{
    public int Overall { get; set; }
    public List<CriterionAggregate> PerCriterion { get; set; } = [];
    public List<SectionScore> Sections { get; set; } = [];
}

public sealed class CriterionAggregate
{
    public string CriterionId { get; set; } = "";
    public string Criterion { get; set; } = "";
    public double? WeightPct { get; set; }
    /// <summary>Mean 0-5 over the mapped (else applicable) parts; 0 when no part addresses the criterion.</summary>
    public double Score { get; set; }
    public int Parts { get; set; }
    /// <summary>Weakest applicable part and its rationale (where the proposal loses most).</summary>
    public string? Weakest { get; set; }
}

/// <summary>
/// Scores ONE part of the proposal against the client's evaluation criteria, the way the client's evaluation committee
/// would (0-5 per criterion, rationale, where we lose points, findings). The single place of this prompt and schema:
/// used by the eval loop (project aggregate via <see cref="ScoreProposalAsync"/>) and meant for the live section
/// scorecard, so the offline metric is what the expert sees.
/// </summary>
public sealed class SectionJudge(AgentLoop loop)
{
    public static readonly string[] FindingKinds = ["style", "missing-fact", "decision", "compliance"];

    /// <summary>Qualitative criterion added automatically when an RFP evaluates purely on price, so non-commercial sections are still scored.</summary>
    public static readonly JudgeCriterion QualityCriterion = new(
        "Q1",
        "Overall section quality: client-specific fit, completeness, concreteness, client-ready tone and credibility",
        null);

    public static bool IsPriceOnly(IReadOnlyList<JudgeCriterion> criteria)
        => criteria.Count == 1 && System.Text.RegularExpressions.Regex.IsMatch(criteria[0].Criterion, @"\b(price|cost|cena|ceny|cenou|preis|kosten|commercial|tarif)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    private const string SystemPrompt = """
You are a strict member of the client's evaluation committee. You score ONE part of a bid proposal against the client's
evaluation criteria, exactly as the committee would score it as submitted now.

For every criterion:
- applicable: true when the committee would look at this part to score the criterion: the criteria the outline hint
  names, plus any other criterion this part substantially answers (a qualitative "Overall section quality" criterion Q1
  is ALWAYS applicable). A passing mention (a cover letter or summary naming the price or the team) is not applicable
  for a price-specific criterion; such parts are scored on the criteria they really carry.
- score 0-5: 0 nothing usable, 1 weak, 2 below expectations, 3 acceptable, 4 good, 5 excellent and fully convincing.
  Placeholders and open gaps ([TBD …]), bloated empty [TBD] tables, hedging, generic claims without evidence, unanswered
  client requirements, ignored client format rules, leaked internal notes ("Internal – not for submission", approval
  tables, CFO rules, meta-commentary about missing KB files), raw [RFP p. N] bracket clutter in prose, untranslated
  headings, or wrong currency/governing law for the client's jurisdiction all lower the score. For a price criterion judge
  completeness, clarity and plausibility of the commercial content, not whether it is cheap.
- rationale: one sentence. whereWeLosePoints: the concrete gaps (max 4, short).
findings (max 8): ALWAYS report concrete improvements whenever this part has gaps, placeholders, weak generic prose,
  untranslated headings, leaked internal text, or compliance flaws — even if a price criterion does not apply. Each with kind:
  "missing-fact" (a figure, name, date or proof the client needs is missing),
  "decision" (a position or choice is left open or hedged),
  "compliance" (a client requirement, mandate, jurisdiction/currency or format rule is not met or not answered),
  "style" (structure, length, tone, client terminology, untranslated headings, leaked internal notes, filler).
  quote: a short verbatim passage of the part the finding refers to, when there is one.
Write everything in English, whatever the language of the part. Call submit_score once.
""";

    private const string Schema = """
{"type":"object","properties":{
 "criteria":{"type":"array","items":{"type":"object","properties":{
   "id":{"type":"string"},"applicable":{"type":"boolean"},"score":{"type":"integer","minimum":0,"maximum":5},
   "rationale":{"type":"string"},"whereWeLosePoints":{"type":"array","items":{"type":"string"}}},
   "required":["id","applicable","score","rationale"]}},
 "findings":{"type":"array","items":{"type":"object","properties":{
   "text":{"type":"string"},"kind":{"type":"string","enum":["style","missing-fact","decision","compliance"]},"quote":{"type":"string"}},
   "required":["text","kind"]}}},
 "required":["criteria","findings"]}
""";

    /// <summary>The client's criteria from the brief as C1..Cn (the ids the outline planner's coversCriteria uses).</summary>
    public static List<JudgeCriterion> CriteriaFrom(RfpBrief? brief)
        => brief?.EvaluationCriteria.Select((c, i) => new JudgeCriterion($"C{i + 1}", c.Criterion, c.WeightPct)).ToList() ?? [];

    /// <summary>Criterion ids the outline says this section earns points for (empty when unknown).</summary>
    public static List<string> CoveredBy(Section s, OutlinePlan? plan)
        => plan?.Sections.FirstOrDefault(p => p.SectionId == s.Id)?.CoversCriteria ?? [];

    /// <param name="covered">Criterion ids the section is meant to cover (outline hint); empty = unknown.</param>
    /// <param name="tender">Tender summary for context (usually <see cref="RfpBrief.Format"/>); trimmed to 25 000 chars.</param>
    public async Task<SectionScore> ScoreAsync(Section section, SectionConfig? config, string tender, IReadOnlyList<JudgeCriterion> criteria,
        IReadOnlyCollection<string> covered, CancellationToken ct)
    {
        if (criteria.Count == 0) throw new ArgumentException("at least one criterion is needed", nameof(criteria));
        SectionScore? result = null;
        var profile = new AgentProfile
        {
            Name = "section-judge",
            SystemPrompt = SystemPrompt,
            Tools = [],
            TerminalTool = "submit_score",
            TerminalDescription = "Submit the scores and findings for this part. Ends the run.",
            TerminalSchema = Schema,
            MaxTurns = 4,
            ReasoningEffort = "medium",
            OnTerminal = (args, attempt) =>
            {
                var errors = new List<string>();
                var r = Parse(args, section, criteria, errors);
                if (errors.Count > 0 && attempt == 1) return Task.FromResult<string?>(string.Join("\n", errors.Select(e => "- " + e)));
                result = r;
                return Task.FromResult<string?>(null);
            },
        };
        var sb = new StringBuilder();
        sb.AppendLine("TENDER (summary of the client's RFP):");
        sb.AppendLine(tender.Length <= 25_000 ? tender : tender[..25_000] + "\n[… truncated]");
        sb.AppendLine("\nEVALUATION CRITERIA:");
        foreach (var c in criteria) sb.AppendLine($"- {c.Id}: {c.Criterion}{(c.WeightPct is { } w ? $" ({w:0.#} %)" : "")}");
        sb.AppendLine($"\nPART: {section.Number} \"{section.Title}\" (type {section.ConfigKey}{(section.OutputForm == OutputForm.Slides ? ", delivered as slides" : "")})");
        if (config is not null) sb.AppendLine($"What this type of part must contain: {config.Content}");
        if (!string.IsNullOrWhiteSpace(section.RfpRef)) sb.AppendLine($"RFP point it answers: {section.RfpRef}");
        if (!string.IsNullOrWhiteSpace(section.Instructions)) sb.AppendLine($"Instructions for this part: {section.Instructions}");
        if (section.ExtraChecklist.Count > 0) sb.AppendLine("What the client asks to see here: " + string.Join("; ", section.ExtraChecklist.Select(i => i.Text)));
        sb.AppendLine(covered.Count > 0 ? $"Outline hint: this part is meant to earn points for {string.Join(", ", covered)}." : "Outline hint: none.");
        sb.AppendLine("\nCONTENT:\n<<<");
        sb.AppendLine(section.Content.Length == 0 ? "(empty)" : EventWriter.Trim(section.Content, 40_000));
        sb.AppendLine(">>>");
        var messages = new List<LlmMessage> { new("system", SystemPrompt), new("user", sb.ToString()) };
        var run = await loop.RunAsync(profile, messages, section.ProjectId, section.Id, $"{section.Title} · judge", ct);
        if (!run.Finished || result is null) throw new InvalidOperationException("The section judge did not submit a score.");
        return result;
    }

    /// <summary>Scores every included part (at most <paramref name="concurrency"/> at a time) and aggregates per criterion.</summary>
    /// <param name="judgeFor">Creates a judge per part (each needs its own scope / AgentLoop when run concurrently).</param>
    public static async Task<ProposalScore> ScoreProposalAsync(Func<SectionJudge> judgeFor, IReadOnlyList<Section> included, IReadOnlyDictionary<string, SectionConfig> configs,
        string tender, IReadOnlyList<JudgeCriterion> criteria, OutlinePlan? plan, int concurrency, CancellationToken ct)
    {
        var scores = new SectionScore[included.Count];
        await Parallel.ForEachAsync(Enumerable.Range(0, included.Count), new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, concurrency), CancellationToken = ct },
            async (i, token) =>
            {
                var s = included[i];
                for (var attempt = 1; ; attempt++)
                {
                    try
                    {
                        scores[i] = await judgeFor().ScoreAsync(s, configs.GetValueOrDefault(s.ConfigKey), tender, criteria, CoveredBy(s, plan), token);
                        scores[i].Covered = CoveredBy(s, plan);
                        break;
                    }
                    catch (Exception ex) when (!token.IsCancellationRequested && attempt < 2 && ex is not ArgumentException) { }
                    catch (Exception ex) when (!token.IsCancellationRequested)
                    {
                        // one slow or failed call must not sink the whole score: the part counts as not scored
                        scores[i] = new SectionScore
                        {
                            SectionId = s.Id, Title = s.Title,
                            PerCriterion = criteria.Select(c => new CriterionVerdict { CriterionId = c.Id, Criterion = c.Criterion, WeightPct = c.WeightPct, Applicable = false, Rationale = "not scored" }).ToList(),
                            Findings = [new JudgeFinding { Kind = "style", Text = $"Not scored: {EventWriter.Trim(ex.Message, 160)}" }],
                        };
                        break;
                    }
                }
            });
        return Aggregate(scores.ToList(), criteria);
    }

    public static ProposalScore Aggregate(List<SectionScore> sections, IReadOnlyList<JudgeCriterion> criteria)
    {
        var per = criteria.Select(c =>
        {
            // the parts the outline maps to the criterion count first; other applicable parts only when none is mapped
            var all = sections.Select(s => (s, v: s.PerCriterion.FirstOrDefault(x => x.CriterionId == c.Id))).Where(x => x.v is { Applicable: true }).ToList();
            var mapped = all.Where(x => x.s.Covered.Contains(c.Id, StringComparer.OrdinalIgnoreCase)).ToList();
            var hits = mapped.Count > 0 ? mapped : all;
            var weakest = hits.OrderBy(x => x.v!.Score).FirstOrDefault();
            return new CriterionAggregate
            {
                CriterionId = c.Id, Criterion = c.Criterion, WeightPct = c.WeightPct, Parts = hits.Count,
                Score = hits.Count == 0 ? 0 : Math.Round(hits.Average(x => x.v!.Score), 2),
                Weakest = weakest.s is null ? "no part addresses this criterion" : $"{weakest.s.Title} ({weakest.v!.Score}/5): {weakest.v.Rationale}",
            };
        }).ToList();
        return new ProposalScore { Sections = sections, PerCriterion = per, Overall = Weighted(per.Select(p => (p.Score, p.WeightPct)).ToList()) };
    }

    /// <summary>Weighted 0-5 scores → 0-100 (equal weights when none are given).</summary>
    public static int Weighted(List<(double Score, double? WeightPct)> scores)
    {
        if (scores.Count == 0) return 0;
        var w = scores.Select(s => s.WeightPct is > 0 ? s.WeightPct.Value : 0).ToList();
        if (w.Sum() <= 0) w = scores.Select(_ => 1.0).ToList();
        return (int)Math.Round(20.0 * scores.Select((s, i) => s.Score * w[i]).Sum() / w.Sum());
    }

    private static SectionScore Parse(JsonElement args, Section s, IReadOnlyList<JudgeCriterion> criteria, List<string> errors)
    {
        var byId = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        if (args.TryGetProperty("criteria", out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var el in arr.EnumerateArray()) byId.TryAdd(AgentLoop.Str(el, "id"), el);
        var per = new List<CriterionVerdict>();
        foreach (var c in criteria)
        {
            var v = new CriterionVerdict { CriterionId = c.Id, Criterion = c.Criterion, WeightPct = c.WeightPct };
            if (byId.TryGetValue(c.Id, out var el))
            {
                v.Applicable = !(el.TryGetProperty("applicable", out var a) && a.ValueKind == JsonValueKind.False);
                v.Score = el.TryGetProperty("score", out var sc) && sc.TryGetInt32(out var n) ? Math.Clamp(n, 0, 5) : 0;
                v.Rationale = AgentLoop.Str(el, "rationale");
                if (el.TryGetProperty("whereWeLosePoints", out var w) && w.ValueKind == JsonValueKind.Array)
                    v.WhereWeLosePoints = w.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).Take(4).ToList();
            }
            else { errors.Add($"criterion {c.Id} has no score"); v.Applicable = false; v.Rationale = "not scored"; }
            per.Add(v);
        }
        var findings = new List<JudgeFinding>();
        if (args.TryGetProperty("findings", out var fa) && fa.ValueKind == JsonValueKind.Array)
            foreach (var f in fa.EnumerateArray().Take(8))
            {
                var kind = AgentLoop.Str(f, "kind");
                var quote = AgentLoop.Str(f, "quote").Trim();
                findings.Add(new JudgeFinding
                {
                    Text = AgentLoop.Str(f, "text"),
                    Kind = FindingKinds.Contains(kind) ? kind : "style",
                    Quote = quote.Length > 0 && s.Content.Contains(quote, StringComparison.Ordinal) ? quote : null,
                });
            }
        var applicable = per.Where(p => p.Applicable).ToList();
        return new SectionScore
        {
            SectionId = s.Id, Title = s.Title, PerCriterion = per, Findings = findings,
            Overall = applicable.Count == 0 ? null : Weighted(applicable.Select(p => ((double)p.Score, p.WeightPct)).ToList()),
        };
    }
}
