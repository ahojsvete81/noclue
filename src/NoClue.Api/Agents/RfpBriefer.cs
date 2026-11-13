using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using NoClue.Api.Data;

namespace NoClue.Api.Agents;

/// <summary>Structured reading of the RFP, built once per analysis. Every section drafter gets it.</summary>
public sealed class RfpBrief
{
    public string Summary { get; set; } = "";
    public string Client { get; set; } = "";
    public List<string> Objectives { get; set; } = [];
    public List<string> Scope { get; set; } = [];
    public List<BriefRequirement> Requirements { get; set; } = [];
    public List<BriefCriterion> EvaluationCriteria { get; set; } = [];
    public List<string> QualificationCriteria { get; set; } = [];
    public List<BriefDeadline> Deadlines { get; set; } = [];
    public List<string> SubmissionRules { get; set; } = [];
    public List<string> CommercialFormat { get; set; } = [];
    public List<string> LegalTerms { get; set; } = [];
    public List<string> Constraints { get; set; } = [];
    public List<string> Ambiguities { get; set; } = [];
    /// <summary>Number of RFP files the brief was built from (a deleted or added file makes it stale).</summary>
    public int FileCount { get; set; }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static RfpBrief? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<RfpBrief>(json, Json); }
        catch (JsonException) { return null; }
    }

    /// <summary>Compact text block for prompts.</summary>
    public string Format()
    {
        var sb = new StringBuilder();
        void List(string title, List<string> items)
        {
            if (items.Count == 0) return;
            sb.AppendLine($"{title}:");
            foreach (var i in items) sb.AppendLine($"- {i}");
        }
        if (Client.Length > 0) sb.AppendLine($"Client: {Client}");
        if (Summary.Length > 0) sb.AppendLine($"Summary: {Summary}");
        List("Objectives", Objectives);
        List("Scope", Scope);
        if (EvaluationCriteria.Count > 0)
            sb.AppendLine("Evaluation criteria (what the evaluator scores): " + string.Join("; ", EvaluationCriteria.Select(c => c.WeightPct is { } w ? $"{c.Criterion} {w:0.#} %" : c.Criterion)));
        List("Qualification criteria (pass/fail)", QualificationCriteria);
        if (Deadlines.Count > 0)
        {
            sb.AppendLine("Deadlines and dates:");
            foreach (var d in Deadlines) sb.AppendLine($"- {d.What}: {d.Date}");
        }
        List("Submission rules", SubmissionRules);
        List("Commercial format", CommercialFormat);
        List("Legal terms of the client", LegalTerms);
        List("Constraints and client mandates", Constraints);
        List("Ambiguities and contradictions (candidates for clarification questions)", Ambiguities);
        if (Requirements.Count > 0)
        {
            sb.AppendLine($"Requirements ({Requirements.Count}, IDs exactly as in the RFP):");
            foreach (var r in Requirements) sb.AppendLine($"- {r.Id} [{r.Priority}{(r.Category.Length > 0 ? ", " + r.Category : "")}] {r.Text}");
        }
        return sb.ToString();
    }
}

public sealed class BriefRequirement
{
    public string Id { get; set; } = "";
    public string Priority { get; set; } = "";   // MUST | SHOULD | COULD | unknown
    public string Category { get; set; } = "";
    public string Text { get; set; } = "";
}

public sealed class BriefCriterion
{
    public string Criterion { get; set; } = "";
    public double? WeightPct { get; set; }
}

public sealed class BriefDeadline
{
    public string What { get; set; } = "";
    public string Date { get; set; } = "";
}

/// <summary>Briefer profile: reads the whole RFP once and returns <see cref="RfpBrief"/>. Terminal tool: submit_brief.</summary>
public sealed partial class RfpBriefer(AgentLoop loop)
{
    private const string SystemPrompt = """
You are the NoClue RFP analyst. You read a customer's RFP (request for proposal) once, completely, and extract a structured
brief that every proposal writer of our bid team will rely on. Precision beats elegance: a missing MUST requirement or a
wrong weight costs the bid.

Rules
- Only what the RFP says. Never add requirements, numbers or dates that are not in it.
- requirements: EVERY requirement that has an ID in the RFP or its annexes (functional, non-functional, security, service,
  ...), with the ID exactly as written, priority (MUST / SHOULD / COULD as the RFP states it, "unknown" if not stated),
  a short category and a short paraphrase (at most ~25 words). Requirements without IDs that are clearly mandatory go in
  constraints instead.
- evaluationCriteria: each criterion with its weight in percent as stated.
- deadlines: every date that matters (questions deadline, submission, award, start, go-live, milestones) with the date as written.
- ambiguities: contradictions, unclear or missing points we should ask the client about (e.g. two different regions,
  a deadline that conflicts with scope). Be specific and cite the section or page.
- Write the brief in the language of the RFP.
Work plan: the RFP text is below; if it is truncated, use read_rfp to read the rest. Then call submit_brief once.
""";

    private const string Schema = """
{"type":"object","properties":{
 "summary":{"type":"string","description":"3-5 sentences: who the client is, what they buy, why, by when."},
 "client":{"type":"string","description":"Client name, industry, size if stated."},
 "objectives":{"type":"array","items":{"type":"string"}},
 "scope":{"type":"array","items":{"type":"string"}},
 "requirements":{"type":"array","items":{"type":"object","properties":{
   "id":{"type":"string"},"priority":{"type":"string","enum":["MUST","SHOULD","COULD","unknown"]},
   "category":{"type":"string"},"text":{"type":"string"}},"required":["id","priority","text"]}},
 "evaluationCriteria":{"type":"array","items":{"type":"object","properties":{
   "criterion":{"type":"string"},"weightPct":{"type":"number"}},"required":["criterion"]}},
 "qualificationCriteria":{"type":"array","items":{"type":"string"}},
 "deadlines":{"type":"array","items":{"type":"object","properties":{"what":{"type":"string"},"date":{"type":"string"}},"required":["what","date"]}},
 "submissionRules":{"type":"array","items":{"type":"string"},"description":"format, page limits, language, channel, required forms"},
 "commercialFormat":{"type":"array","items":{"type":"string"}},
 "legalTerms":{"type":"array","items":{"type":"string"},"description":"liability, penalties, IP, warranty, governing law, other contract terms"},
 "constraints":{"type":"array","items":{"type":"string"},"description":"client mandates: hosting, identity, technology, regulation, budget"},
 "ambiguities":{"type":"array","items":{"type":"string"}}},
 "required":["summary","requirements","evaluationCriteria","deadlines"]}
""";

    [GeneratedRegex(@"\b([A-Z]{1,6})-(\d{1,4})\b")]
    private static partial Regex IdRx();

    /// <summary>Requirement-like IDs in the RFP: prefixes used by at least three distinct IDs (FR-01, NFR-03, ...).</summary>
    public static List<(string Id, string Line)> ScanRequirementIds(IEnumerable<ProjectFile> rfp)
    {
        var found = new List<(string Id, string Prefix, string Line)>();
        foreach (var f in rfp)
            foreach (var line in f.Text.Split('\n'))
                foreach (Match m in IdRx().Matches(line))
                    if (found.All(x => x.Id != m.Value)) found.Add((m.Value, m.Groups[1].Value, line.Trim()));
        var prefixes = found.GroupBy(x => x.Prefix).Where(g => g.Count() >= 3).Select(g => g.Key).ToHashSet();
        return found.Where(x => prefixes.Contains(x.Prefix)).Select(x => (x.Id, x.Line)).ToList();
    }

    public async Task<RfpBrief?> BriefAsync(KnowledgeContext ctx, CancellationToken ct)
    {
        if (ctx.RfpFiles.Count == 0) return null;
        var scanned = ScanRequirementIds(ctx.RfpFiles);
        var rfpText = string.Join("\n", ctx.RfpFiles.Select(f => f.Text));
        RfpBrief? result = null;

        var profile = new AgentProfile
        {
            Name = "rfp-briefer",
            SystemPrompt = SystemPrompt,
            Tools = [SharedTools.ReadRfp(ctx)],
            TerminalTool = "submit_brief",
            TerminalDescription = "Submit the structured RFP brief. Ends the run.",
            TerminalSchema = Schema,
            MaxTurns = 8,
            ReasoningEffort = "medium",
            OnTerminal = (args, attempt) =>
            {
                var errors = new List<string>();
                var brief = Validate(args, rfpText, scanned, errors, final: attempt >= 2);
                if (errors.Count > 0 && attempt == 1) return Task.FromResult<string?>(string.Join("\n", errors.Select(e => "- " + e)));
                result = brief;
                return Task.FromResult<string?>(null);
            },
        };

        var sb = new StringBuilder();
        sb.AppendLine($"Project: {ctx.Project.Name} for customer {ctx.Project.Customer}.");
        sb.AppendLine($"Language of the RFP: {SectionDrafter.DetectLanguage(rfpText)}.");
        if (scanned.Count > 0) sb.AppendLine($"The engine found {scanned.Count} requirement IDs in the RFP: {string.Join(", ", scanned.Select(x => x.Id))}. Every one must be in requirements.");
        var budget = 60000;
        foreach (var f in ctx.RfpFiles)
        {
            var text = f.Text.Length <= budget ? f.Text : f.Text[..budget] + "\n[... truncated, use read_rfp to read the rest ...]";
            budget = Math.Max(0, budget - text.Length);
            sb.AppendLine($"RFP file \"{f.FileName}\" ({f.PageCount} pages):\n<<<\n{text}\n>>>");
            if (budget == 0) break;
        }

        var messages = new List<LlmMessage> { new("system", SystemPrompt), new("user", sb.ToString()) };
        var run = await loop.RunAsync(profile, messages, ctx.Project.Id, null, "RFP brief", ct);
        return run.Finished ? result : null;
    }

    private static RfpBrief Validate(JsonElement a, string rfpText, List<(string Id, string Line)> scanned, List<string> errors, bool final)
    {
        static List<string> Strs(JsonElement a, string name)
            => a.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
                ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!.Trim()).Where(x => x.Length > 0).ToList()
                : [];

        var b = new RfpBrief
        {
            Summary = AgentLoop.Str(a, "summary").Trim(),
            Client = AgentLoop.Str(a, "client").Trim(),
            Objectives = Strs(a, "objectives"),
            Scope = Strs(a, "scope"),
            QualificationCriteria = Strs(a, "qualificationCriteria"),
            SubmissionRules = Strs(a, "submissionRules"),
            CommercialFormat = Strs(a, "commercialFormat"),
            LegalTerms = Strs(a, "legalTerms"),
            Constraints = Strs(a, "constraints"),
            Ambiguities = Strs(a, "ambiguities"),
        };

        if (a.TryGetProperty("requirements", out var reqs) && reqs.ValueKind == JsonValueKind.Array)
            foreach (var r in reqs.EnumerateArray())
            {
                var id = AgentLoop.Str(r, "id").Trim();
                if (id.Length == 0) continue;
                if (!rfpText.Contains(id, StringComparison.Ordinal)) { errors.Add($"requirement ID '{id}' does not appear in the RFP; use IDs exactly as written"); continue; }
                if (b.Requirements.Any(x => x.Id == id)) { errors.Add($"requirement '{id}' listed twice"); continue; }
                var prio = AgentLoop.Str(r, "priority").Trim();
                b.Requirements.Add(new BriefRequirement
                {
                    Id = id,
                    Priority = prio is "MUST" or "SHOULD" or "COULD" ? prio : "unknown",
                    Category = AgentLoop.Str(r, "category").Trim(),
                    Text = AgentLoop.Str(r, "text").Trim(),
                });
            }
        var missing = scanned.Where(s => b.Requirements.All(r => r.Id != s.Id)).ToList();
        if (missing.Count > 0)
        {
            errors.Add($"these requirement IDs are in the RFP but not in requirements: {string.Join(", ", missing.Select(m => m.Id))}");
            if (final)   // deterministic fallback: take the RFP line as it is
                foreach (var m in missing)
                    b.Requirements.Add(new BriefRequirement
                    {
                        Id = m.Id,
                        Priority = m.Line.Contains("MUST") ? "MUST" : m.Line.Contains("SHOULD") ? "SHOULD" : m.Line.Contains("COULD") ? "COULD" : "unknown",
                        Text = EventWriter.Trim(m.Line.Replace("|", " ").Trim(), 200),
                    });
        }
        b.Requirements = b.Requirements.OrderBy(r => scanned.FindIndex(s => s.Id == r.Id) is var i && i >= 0 ? i : int.MaxValue).ToList();

        if (a.TryGetProperty("evaluationCriteria", out var crit) && crit.ValueKind == JsonValueKind.Array)
            foreach (var c in crit.EnumerateArray())
            {
                var name = AgentLoop.Str(c, "criterion").Trim();
                if (name.Length == 0) continue;
                double? w = c.TryGetProperty("weightPct", out var wv) && wv.ValueKind == JsonValueKind.Number ? wv.GetDouble() : null;
                b.EvaluationCriteria.Add(new BriefCriterion { Criterion = name, WeightPct = w });
            }
        var weights = b.EvaluationCriteria.Where(c => c.WeightPct is not null).Sum(c => c.WeightPct!.Value);
        if (b.EvaluationCriteria.Any(c => c.WeightPct is not null) && Math.Abs(weights - 100) > 5)
            errors.Add($"evaluation criteria weights sum to {weights:0.#} %, not 100 %; check the RFP");

        if (a.TryGetProperty("deadlines", out var dl) && dl.ValueKind == JsonValueKind.Array)
            foreach (var d in dl.EnumerateArray())
            {
                var what = AgentLoop.Str(d, "what").Trim();
                var date = AgentLoop.Str(d, "date").Trim();
                if (what.Length > 0 && date.Length > 0) b.Deadlines.Add(new BriefDeadline { What = what, Date = date });
            }
        if (b.Summary.Length == 0) errors.Add("summary is empty");
        return b;
    }
}
