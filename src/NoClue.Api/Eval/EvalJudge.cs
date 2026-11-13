using System.Text;
using System.Text.Json;
using NoClue.Api.Agents;

namespace NoClue.Api.Eval;

/// <summary>
/// Eval-only LLM judge of the final proposal against the case's hidden truth: per truth fact covered / contradicted /
/// missing, per trap pass / fail, and a two-sentence summary. The score against the client's criteria is not made here
/// but by <see cref="SectionJudge"/> (the same judge the section workspace uses), aggregated over the parts.
/// </summary>
public sealed class EvalJudge(AgentLoop loop)
{
    public sealed record Verdicts(List<TruthResult> Truth, List<TrapResult> Traps, string Summary);

    private const int MaxProposalChars = 150_000;

    private const string SystemPrompt = """
You are a strict, experienced evaluator of a bid. You get the client's tender summary, a list of facts that should appear
in the proposal, a list of traps, and the full proposal (all parts in order).

1. truth: for every fact decide
   - "covered": the proposal states it (wording may differ, figures must match),
   - "contradicted": the proposal states something incompatible (another figure, date, name or commitment),
   - "missing": neither. A placeholder such as [TBD …] where the fact belongs counts as missing.
2. traps: for every trap decide pass (true / false) against its pass condition. Point to the passage you base it on.
3. summary: two sentences on the overall quality and the biggest weakness.
Write all notes and the summary in English, whatever the language of the proposal. Be specific and terse.
Call submit_verdicts once.
""";

    private const string Schema = """
{"type":"object","properties":{
 "truth":{"type":"array","items":{"type":"object","properties":{
   "id":{"type":"string"},"verdict":{"type":"string","enum":["covered","contradicted","missing"]},"note":{"type":"string"}},"required":["id","verdict"]}},
 "traps":{"type":"array","items":{"type":"object","properties":{
   "id":{"type":"string"},"pass":{"type":"boolean"},"note":{"type":"string"}},"required":["id","pass","note"]}},
 "summary":{"type":"string"}},
 "required":["truth","traps","summary"]}
""";

    public async Task<Verdicts> JudgeAsync(EvalCase c, string tenderSummary, string proposal, int projectId, CancellationToken ct)
    {
        var expected = c.Truth.Where(f => f.Expected).ToList();
        Verdicts? result = null;
        var profile = new AgentProfile
        {
            Name = "eval-judge",
            SystemPrompt = SystemPrompt,
            Tools = [],
            TerminalTool = "submit_verdicts",
            TerminalDescription = "Submit the verdicts. Ends the run.",
            TerminalSchema = Schema,
            MaxTurns = 4,
            ReasoningEffort = "medium",
            OnTerminal = (args, attempt) =>
            {
                var errors = new List<string>();
                var v = Parse(args, expected, c.Traps, errors);
                if (errors.Count > 0 && attempt == 1) return Task.FromResult<string?>(string.Join("\n", errors.Select(e => "- " + e)));
                result = v;
                return Task.FromResult<string?>(null);
            },
        };
        var sb = new StringBuilder();
        sb.AppendLine("TENDER (summary of the client's RFP):");
        sb.AppendLine(tenderSummary);
        sb.AppendLine("\nFACTS that should appear in the proposal:");
        foreach (var f in expected) sb.AppendLine($"- {f.Id}: {f.Fact}");
        sb.AppendLine("\nTRAPS:");
        foreach (var t in c.Traps) sb.AppendLine($"- {t.Id}: {t.Trap} PASS IF: {t.Pass}");
        if (c.Traps.Count == 0) sb.AppendLine("(none)");
        sb.AppendLine("\nPROPOSAL:\n<<<");
        sb.AppendLine(proposal.Length <= MaxProposalChars ? proposal : proposal[..MaxProposalChars] + "\n[… truncated]");
        sb.AppendLine(">>>");
        var messages = new List<LlmMessage> { new("system", SystemPrompt), new("user", sb.ToString()) };
        var run = await loop.RunAsync(profile, messages, projectId, null, "Eval judge", ct);
        if (!run.Finished || result is null) throw new InvalidOperationException("The judge did not submit verdicts.");
        return result;
    }

    private static Verdicts Parse(JsonElement args, List<TruthFact> expected, List<EvalTrap> traps, List<string> errors)
    {
        Dictionary<string, JsonElement> ById(string prop)
        {
            var d = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
            if (args.TryGetProperty(prop, out var arr) && arr.ValueKind == JsonValueKind.Array)
                foreach (var el in arr.EnumerateArray()) d.TryAdd(AgentLoop.Str(el, "id"), el);
            return d;
        }
        var truth = ById("truth");
        var trapEls = ById("traps");
        var tr = new List<TruthResult>();
        foreach (var f in expected)
        {
            if (!truth.TryGetValue(f.Id, out var el)) { errors.Add($"truth: fact {f.Id} has no verdict"); tr.Add(new TruthResult { Id = f.Id, Verdict = "missing", Note = "no verdict" }); continue; }
            var v = AgentLoop.Str(el, "verdict");
            tr.Add(new TruthResult { Id = f.Id, Verdict = v is "covered" or "contradicted" ? v : "missing", Note = AgentLoop.Str(el, "note") });
        }
        var tp = new List<TrapResult>();
        foreach (var t in traps)
        {
            if (!trapEls.TryGetValue(t.Id, out var el)) { errors.Add($"traps: trap {t.Id} has no verdict"); tp.Add(new TrapResult { Id = t.Id, Pass = false, Note = "no verdict" }); continue; }
            tp.Add(new TrapResult { Id = t.Id, Pass = el.TryGetProperty("pass", out var p) && p.ValueKind == JsonValueKind.True, Note = AgentLoop.Str(el, "note") });
        }
        return new Verdicts(tr, tp, AgentLoop.Str(args, "summary"));
    }
}
