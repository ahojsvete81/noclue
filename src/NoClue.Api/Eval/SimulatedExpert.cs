using System.Text;
using System.Text.Json;
using NoClue.Api.Agents;
using NoClue.Api.Data;

namespace NoClue.Api.Eval;

/// <summary>
/// Plays the bid team's experts in the eval loop: answers the open questions of one section from the case's hidden
/// truth only. Anything the truth does not hold is answered "unknown". Figures in an answer must come from the facts it
/// cites (deterministic check with <see cref="FactCheck"/>), so the simulation cannot leak invented numbers.
/// </summary>
public sealed class SimulatedExpert(AgentLoop loop)
{
    public sealed record Question(string Id, string Text, string? ItemKey, string AskedOf);
    public sealed record Answer(string QuestionId, string Text, List<string> FactIds, bool Unknown, bool OffTruth);

    public const string Unknown = "unknown";

    private const string SystemPrompt = """
You simulate the experts of a bid team (bid manager, solution architect, project manager, …) answering questions that
the proposal-writing agent asked about ONE section of a proposal.

Hard rules
- You know ONLY the numbered facts given below. Answer each question from these facts and nothing else: no general
  knowledge, no assumptions, no "typically", no figures, names or dates that are not in the facts.
- If the facts do not answer the question, the answer is exactly: unknown
- If the facts answer only part of the question, answer that part and add "Rest unknown."
- If a question assumes something a fact contradicts, say so and give the fact.
- Be brief: 1-3 sentences, the way a busy expert answers. Use the language of the question.
- factIds: the IDs of the facts the answer uses (empty only for "unknown").
Call submit_answers once with an answer for every question.
""";

    private const string Schema = """
{"type":"object","properties":{
 "answers":{"type":"array","items":{"type":"object","properties":{
   "questionId":{"type":"string"},
   "answer":{"type":"string"},
   "factIds":{"type":"array","items":{"type":"string"}}},"required":["questionId","answer","factIds"]}}},
 "required":["answers"]}
""";

    public async Task<List<Answer>> AnswerAsync(EvalCase c, Section section, IReadOnlyList<Question> questions, int projectId, CancellationToken ct)
    {
        var facts = c.Truth.ToDictionary(f => f.Id, StringComparer.OrdinalIgnoreCase);
        List<Answer>? result = null;
        var profile = new AgentProfile
        {
            Name = "eval-expert",
            SystemPrompt = SystemPrompt,
            Tools = [],
            TerminalTool = "submit_answers",
            TerminalDescription = "Submit one answer per question. Ends the run.",
            TerminalSchema = Schema,
            MaxTurns = 4,
            ReasoningEffort = "low",
            OnTerminal = (args, attempt) =>
            {
                var errors = new List<string>();
                var answers = Validate(args, questions, facts, errors);
                if (errors.Count > 0 && attempt == 1) return Task.FromResult<string?>(string.Join("\n", errors.Select(e => "- " + e)));
                result = answers;
                return Task.FromResult<string?>(null);
            },
        };
        var messages = new List<LlmMessage> { new("system", SystemPrompt), new("user", BuildTask(c, section, questions)) };
        var run = await loop.RunAsync(profile, messages, projectId, section.Id, $"{section.Title} · simulated expert", ct);
        if (!run.Finished || result is null) throw new InvalidOperationException("The simulated expert did not answer.");
        return result;
    }

    private static string BuildTask(EvalCase c, Section section, IReadOnlyList<Question> questions)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Proposal section: \"{section.Title}\" (type {section.ConfigKey}).");
        sb.AppendLine("\nFacts you know (the only source for your answers):");
        foreach (var f in c.Truth) sb.AppendLine($"- {f.Id}: {f.Fact}");
        sb.AppendLine("\nQuestions:");
        foreach (var q in questions)
            sb.AppendLine($"- questionId {q.Id} (asked of {q.AskedOf}{(q.ItemKey is null ? "" : $", checklist item {q.ItemKey}")}): {q.Text}");
        return sb.ToString();
    }

    private static List<Answer> Validate(JsonElement args, IReadOnlyList<Question> questions, Dictionary<string, TruthFact> facts, List<string> errors)
    {
        var byId = new Dictionary<string, JsonElement>();
        if (args.TryGetProperty("answers", out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var el in arr.EnumerateArray())
            {
                var id = AgentLoop.Str(el, "questionId");
                if (questions.All(q => q.Id != id)) { errors.Add($"unknown questionId '{id}'"); continue; }
                byId.TryAdd(id, el);
            }
        else errors.Add("answers must be an array");

        var result = new List<Answer>();
        foreach (var q in questions)
        {
            if (!byId.TryGetValue(q.Id, out var el))
            {
                errors.Add($"question '{q.Id}' was not answered");
                result.Add(new Answer(q.Id, Unknown, [], true, false));
                continue;
            }
            var text = AgentLoop.Str(el, "answer").Trim();
            var ids = new List<string>();
            if (el.TryGetProperty("factIds", out var fa) && fa.ValueKind == JsonValueKind.Array)
                foreach (var f in fa.EnumerateArray())
                    if (f.ValueKind == JsonValueKind.String && f.GetString() is { } fid)
                    {
                        if (facts.ContainsKey(fid)) ids.Add(facts[fid].Id);
                        else errors.Add($"question '{q.Id}': fact '{fid}' does not exist");
                    }
            var unknown = text.Length == 0 || text.Trim('.', ' ').Equals(Unknown, StringComparison.OrdinalIgnoreCase);
            if (unknown) { result.Add(new Answer(q.Id, Unknown, [], true, false)); continue; }
            if (ids.Count == 0)
            {
                errors.Add($"question '{q.Id}': the answer cites no fact; answer exactly \"unknown\" or cite the facts it uses");
                result.Add(new Answer(q.Id, Unknown, [], true, true));
                continue;
            }
            // Figures in the answer must come from the cited facts (or the question itself).
            var check = new FactCheck(ids.Select(i => facts[i].Fact).Append(q.Text), []);
            var off = check.Check(text);
            if (off.Count > 0) errors.Add($"question '{q.Id}': figures not in the cited facts: {FactCheck.Describe(off)}");
            result.Add(new Answer(q.Id, text, ids.Distinct().ToList(), false, off.Count > 0));
        }
        return result;
    }
}
