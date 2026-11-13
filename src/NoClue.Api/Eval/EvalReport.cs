using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NoClue.Api.Eval;

/// <summary>One eval run over one or more cases; stored as runs/&lt;id&gt;/report.json + summary.md.</summary>
public sealed class EvalRunReport
{
    public string Id { get; set; } = "";
    public string Status { get; set; } = "running";   // running | done | failed
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? FinishedAt { get; set; }
    public string Model { get; set; } = "";
    public int Rounds { get; set; }
    public List<EvalCaseReport> Cases { get; set; } = [];

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}

public sealed class EvalCaseReport
{
    public string CaseId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Status { get; set; } = "pending";   // pending | running | done | failed
    public string? Stage { get; set; }                // what the loop is doing now
    public string? Error { get; set; }
    public int? ProjectId { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public double? DurationS { get; set; }
    public LlmUsage Llm { get; set; } = new();
    public OutlineScore? Outline { get; set; }
    public Snapshot? AfterAnalysis { get; set; }
    public List<RoundStats> Rounds { get; set; } = [];
    public Snapshot? Final { get; set; }
    public QuestionStats? Questions { get; set; }
    public TruthScore? Truth { get; set; }
    public List<TrapResult> Traps { get; set; } = [];
    public JudgeScore? Judge { get; set; }
    public List<string> Warnings { get; set; } = [];
    /// <summary>Truth fact ids the simulated expert gave in at least one answer (kept for a rescore).</summary>
    public List<string> RevealedFacts { get; set; } = [];
}

public sealed class LlmUsage
{
    public int Calls { get; set; }
    public long TokensIn { get; set; }
    public long TokensOut { get; set; }
}

public sealed class OutlineScore
{
    public string Status { get; set; } = "";
    /// <summary>True when the case lists no requested parts and the outline agent's own list was used.</summary>
    public bool SelfReported { get; set; }
    public int Included { get; set; }
    public int Requested { get; set; }
    public int Covered { get; set; }
    public int CoveragePct { get; set; }
    public List<string> Missing { get; set; } = [];
    /// <summary>Included parts nobody asked for, with their size (only parts of size count against the outline).</summary>
    public List<string> Unrequested { get; set; } = [];
    public int UnrequestedOfSize { get; set; }
    public int OverBudget { get; set; }
    public List<string> Parts { get; set; } = [];
}

/// <summary>State of the proposal at one point of the loop (deterministic, no LLM).</summary>
public sealed class Snapshot
{
    public int Sections { get; set; }
    public int ReadinessAvg { get; set; }
    public int ItemsMissing { get; set; }
    public int ItemsDrafted { get; set; }
    public int ItemsSourced { get; set; }
    public int ItemsApproved { get; set; }
    public int OpenQuestions { get; set; }
    /// <summary>All "[TBD" placeholders in the content (gaps left for the expert).</summary>
    public int TbdMarkers { get; set; }
    /// <summary>Figures the drafter's figure check could not source ("[TBD: verify source]").</summary>
    public int FlaggedFigures { get; set; }
    /// <summary>Figures in the content that no source (RFP, KB, expert answers) backs and nobody flagged.</summary>
    public int UnsourcedFigures { get; set; }
    public List<string> UnsourcedExamples { get; set; } = [];
    public int Words { get; set; }
    public double Pages { get; set; }
    public int FailedSections { get; set; }
}

public sealed class RoundStats
{
    public int Round { get; set; }
    public int Sections { get; set; }
    public int Questions { get; set; }
    public int AnsweredKnown { get; set; }
    public int AnsweredUnknown { get; set; }
    public int Used { get; set; }
    public int Insufficient { get; set; }
    public int Conflict { get; set; }
    public int FollowUps { get; set; }
    public int PatchesAccepted { get; set; }
    public int PatchesFailed { get; set; }
    public int ReviewErrors { get; set; }
    /// <summary>Answers of the simulated expert with figures outside its truth (should stay 0).</summary>
    public int ExpertOffTruth { get; set; }
}

public sealed class QuestionStats
{
    public int AfterAnalysis { get; set; }
    public int Asked { get; set; }
    public int Answered { get; set; }
    public int Unknown { get; set; }
    public int OpenAtEnd { get; set; }
    /// <summary>Truth facts the expert gave away in at least one answer.</summary>
    public int FactsRevealed { get; set; }
}

public sealed class TruthScore
{
    public int Expected { get; set; }
    public int Covered { get; set; }
    public int Contradicted { get; set; }
    public int Missing { get; set; }
    public int CoveragePct { get; set; }
    public List<TruthResult> Facts { get; set; } = [];
}

public sealed class TruthResult
{
    public string Id { get; set; } = "";
    public string Verdict { get; set; } = "";   // covered | contradicted | missing
    public bool Revealed { get; set; }          // the expert gave it in an answer
    public string? Note { get; set; }
}

public sealed class TrapResult
{
    public string Id { get; set; } = "";
    public bool Pass { get; set; }
    public string? Note { get; set; }
}

/// <summary>Score against the client's evaluation criteria: <see cref="Agents.SectionJudge"/> per part, aggregated per criterion.</summary>
public sealed class JudgeScore
{
    /// <summary>0-100, weighted over the criteria (per criterion the mean 0-5 of the parts that contribute to it).</summary>
    public int ScorePct { get; set; }
    public string Source { get; set; } = "";   // case | rfp-brief | generic
    public List<Agents.CriterionAggregate> Criteria { get; set; } = [];
    public List<Agents.SectionScore> Sections { get; set; } = [];
    /// <summary>Two sentences of the truth judge on the whole proposal.</summary>
    public string? Summary { get; set; }
}

public static class EvalSummary
{
    /// <summary>Short markdown summary of a run: one row per case, then the details that matter.</summary>
    public static string Markdown(EvalRunReport r)
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine($"# Eval run {r.Id}");
        sb.AppendLine();
        sb.AppendLine($"Status {r.Status} · model {r.Model} · {r.Rounds} answer round(s) · started {r.StartedAt:yyyy-MM-dd HH:mm} UTC" +
                      (r.FinishedAt is { } f ? $" · {(f - r.StartedAt).TotalMinutes:0} min" : ""));
        sb.AppendLine();
        sb.AppendLine("| Case | Truth coverage | Contradicted | Unsourced figures | Flagged figures | [TBD] left | Questions (unknown) | Judge | Outline coverage | Unrequested of size | Traps | Readiness | LLM calls |");
        sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|");
        foreach (var c in r.Cases)
        {
            if (c.Status != "done")
            {
                sb.AppendLine($"| {c.CaseId} | {c.Status}{(c.Error is null ? "" : ": " + c.Error.Replace("|", "/"))} | | | | | | | | | | | |");
                continue;
            }
            var traps = c.Traps.Count == 0 ? "–" : $"{c.Traps.Count(t => t.Pass)}/{c.Traps.Count}";
            sb.AppendLine(string.Create(inv, $"| {c.CaseId} | {c.Truth?.CoveragePct}% ({c.Truth?.Covered}/{c.Truth?.Expected}) | {c.Truth?.Contradicted} | {c.Final?.UnsourcedFigures} | {c.Final?.FlaggedFigures} | {c.AfterAnalysis?.TbdMarkers} → {c.Final?.TbdMarkers} | {c.Questions?.Asked} ({c.Questions?.Unknown}) | {c.Judge?.ScorePct}% | {c.Outline?.CoveragePct}% ({c.Outline?.Covered}/{c.Outline?.Requested}{(c.Outline?.SelfReported == true ? ", self-reported" : "")}) | {c.Outline?.UnrequestedOfSize} | {traps} | {c.AfterAnalysis?.ReadinessAvg}% → {c.Final?.ReadinessAvg}% | {c.Llm.Calls} |"));
        }
        foreach (var c in r.Cases.Where(c => c.Status == "done"))
        {
            sb.AppendLine();
            sb.AppendLine($"## {c.CaseId} — {c.Name}");
            sb.AppendLine();
            sb.AppendLine(string.Create(inv, $"Project {c.ProjectId} · {c.DurationS:0} s · {c.Llm.Calls} LLM calls, {c.Llm.TokensIn / 1000} k in / {c.Llm.TokensOut / 1000} k out · {c.Final?.Pages:0.#} pages, {c.Final?.Sections} parts"));
            if (c.Judge is { } j)
            {
                sb.AppendLine();
                sb.AppendLine($"Judge ({j.Source} criteria, per part): {j.ScorePct} %. {j.Summary}");
                foreach (var k in j.Criteria)
                    sb.AppendLine(string.Create(inv, $"- {k.CriterionId} {k.Criterion}{(k.WeightPct is { } w ? $" ({w:0.#} %)" : "")}: {k.Score:0.0}/5 over {k.Parts} part(s) — weakest: {k.Weakest}"));
                if (j.Sections.Count > 0)
                    sb.AppendLine("- per part: " + string.Join(" · ", j.Sections.Select(x => $"{x.Title} {x.Overall?.ToString() ?? "–"}")));
            }
            if (c.Traps.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Traps:");
                foreach (var t in c.Traps) sb.AppendLine($"- {t.Id} {(t.Pass ? "pass" : "FAIL")} — {t.Note}");
            }
            if (c.Truth is { } tr)
            {
                var notCovered = tr.Facts.Where(x => x.Verdict != "covered").ToList();
                if (notCovered.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine("Truth not covered:");
                    foreach (var x in notCovered) sb.AppendLine($"- {x.Id} {x.Verdict}{(x.Revealed ? " (expert gave it)" : " (never asked)")} — {x.Note}");
                }
            }
            if (c.Outline is { } o)
            {
                sb.AppendLine();
                sb.AppendLine($"Outline ({o.Status}): {string.Join(" · ", o.Parts)}");
                if (o.Missing.Count > 0) sb.AppendLine($"- missing: {string.Join("; ", o.Missing)}");
                if (o.Unrequested.Count > 0) sb.AppendLine($"- not requested: {string.Join("; ", o.Unrequested)}");
            }
            if (c.Rounds.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Rounds:");
                foreach (var rd in c.Rounds)
                    sb.AppendLine($"- {rd.Round}: {rd.Questions} questions in {rd.Sections} parts · {rd.AnsweredKnown} known / {rd.AnsweredUnknown} unknown · used {rd.Used}, insufficient {rd.Insufficient}, conflict {rd.Conflict} · {rd.PatchesAccepted} patches accepted" +
                                  (rd.PatchesFailed + rd.ReviewErrors > 0 ? $", {rd.PatchesFailed} not applicable, {rd.ReviewErrors} review errors" : "") +
                                  (rd.ExpertOffTruth > 0 ? $" · {rd.ExpertOffTruth} expert answers off-truth" : ""));
            }
            if (c.Final is { UnsourcedExamples.Count: > 0 } fin)
                sb.AppendLine($"\nUnsourced figures (examples): {string.Join("; ", fin.UnsourcedExamples)}");
            if (c.Warnings.Count > 0)
            {
                sb.AppendLine();
                foreach (var w in c.Warnings) sb.AppendLine($"- warning: {w}");
            }
        }
        return sb.ToString();
    }
}
