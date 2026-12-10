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
    /// <summary>Entries of the client's issue / risk / problem lists (ISS-01, RISK-03, ...): context, not requirements (DR-10).</summary>
    public List<BriefIssue> Issues { get; set; } = [];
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
    /// <summary>Shape version; a brief of an older version is rebuilt (3: requirements extracted also for prose RFPs without explicit IDs).</summary>
    public int Version { get; set; }
    public const int CurrentVersion = 3;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static RfpBrief? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        RfpBrief? b;
        try { b = JsonSerializer.Deserialize<RfpBrief>(json, Json); }
        catch (JsonException) { return null; }
        // A brief from before DR-10 lists issue IDs (ISS-01, ...) as requirements; read it the new way until it is rebuilt.
        if (b is not null && b.Version < 2)
            foreach (var r in b.Requirements.Where(r => RfpBriefer.IsIssuePrefix(RfpBriefer.PrefixOf(r.Id))).ToList())
            {
                b.Requirements.Remove(r);
                b.Issues.Add(new BriefIssue { Id = r.Id, Kind = "issue", Text = r.Text });
            }
        return b;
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
        if (Issues.Count > 0)
        {
            sb.AppendLine($"Issues and risks the client lists ({Issues.Count}; the client's situation and pain points, NOT requirements: " +
                          "no compliance-matrix row; use them in the understanding, solution benefits and risks):");
            foreach (var i in Issues) sb.AppendLine($"- {i.Id} [{i.Kind}] {i.Text}");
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

public sealed class BriefIssue
{
    public string Id { get; set; } = "";
    public string Kind { get; set; } = "";       // issue | risk | other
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
You are the Proposal Manager RFP analyst. You read a customer's RFP (request for proposal) once, completely, and extract a structured
brief that every proposal writer of our bid team will rely on. Precision beats elegance: a missing MUST requirement or a
wrong weight costs the bid.

Rules
- Only what the RFP says. Never add requirements, numbers or dates that are not in it.
- requirements: EVERY requirement that has an ID in the RFP or its annexes (functional, non-functional, security, service,
  ...), with the ID exactly as written, priority (MUST / SHOULD / COULD as the RFP states it, "unknown" if not stated),
  a short category and a short paraphrase (at most ~25 words).
  When the RFP has NO explicit requirement IDs (prose or bullet-point tenders, common in Czech/EU public tenders), extract
  the concrete functional, technical, integration, security, delivery and SLA requirements from the text and assign
  sequential IDs REQ-01, REQ-02, ... (up to 25 concise requirements, MUST for mandatory / "musí", SHOULD for preferred,
  COULD for optional / "nemandatorně").
- issues: entries of the client's lists of current problems, issues, risks, pain points or open points (IDs like ISS-01,
  RISK-03, P-02, sheets or chapters such as "Current issues", "Known risks", "Probleme heute"). They describe the
  client's situation, not what the bidder must deliver: put them in issues (kind issue / risk / other, short paraphrase),
  NEVER in requirements. A requirement that refers to an issue ("see ISS-04") stays a requirement. Every ID the engine
  lists goes into exactly one of requirements or issues.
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
 "ambiguities":{"type":"array","items":{"type":"string"}},
 "issues":{"type":"array","description":"entries of the client's issue / risk / problem lists; not requirements","items":{"type":"object","properties":{
   "id":{"type":"string"},"kind":{"type":"string","enum":["issue","risk","other"]},"text":{"type":"string"}},"required":["id","text"]}}},
 "required":["summary","requirements","evaluationCriteria","deadlines"]}
""";

    [GeneratedRegex(@"\b([A-Z]{1,6})-(\d{1,4})\b")]
    private static partial Regex IdRx();

    // Words that mark a list of the client's problems / risks (EN, DE, CZ, SK, PL) in a sheet name, heading or ID column.
    [GeneratedRegex(@"(?i)\b(issues?|risks?|problems?|pain\s*points?|incidents?|defects?|complaints?|open\s+points?|lessons?\s+learned|risik\w*|problem\w*|mängel|mangel|störung\w*|schwachstell\w*|rizik\w*|problém\w*|potíž\w*|závad\w*|ryzyk\w*)")]
    private static partial Regex IssueWordRx();

    [GeneratedRegex(@"(?i)(requirement|anforderung|lastenheft|požadav|wymagan|compliance|specification|spezifikation)")]
    private static partial Regex RequirementWordRx();

    // a spreadsheet row as SpreadsheetText writes it: "<sheet> row 12 | <header>: <value> | ..."
    [GeneratedRegex(@"^(.+?) row \d+ \| ([^|:]+): ([^|]+?)\s*(\||$)")]
    private static partial Regex SheetRowRx();

    /// <summary>Prefixes that always name an entry of an issue / risk list, never a requirement.</summary>
    private static readonly HashSet<string> IssuePrefixes = new(StringComparer.Ordinal) { "ISS", "ISSUE", "RISK", "RSK", "PRB", "PROB", "PAIN", "INC", "BUG", "DEF", "LL" };
    /// <summary>Prefixes that always name a requirement.</summary>
    private static readonly HashSet<string> RequirementPrefixes = new(StringComparer.Ordinal) { "FR", "NFR", "REQ", "SR", "BR", "TR", "UR", "QR", "SEC", "FA", "NFA", "ANF", "AF", "NF", "SLA" };

    /// <summary>
    /// An ID found in the RFP and the line it first appears on. Kind: "requirement" / "issue" when the prefix or the place
    /// its IDs are defined says so, "unclear" otherwise (treated as a requirement, but the model may classify it).
    /// </summary>
    public sealed record ScannedId(string Id, string Prefix, string Line, string Kind)
    {
        public bool IsIssue => Kind == "issue";
    }

    public static bool IsIssuePrefix(string prefix) => IssuePrefixes.Contains(prefix);
    public static bool IsRequirementPrefix(string prefix) => RequirementPrefixes.Contains(prefix);
    public static string PrefixOf(string id) => IdRx().Match(id) is { Success: true } m ? m.Groups[1].Value : "";

    /// <summary>
    /// List-like IDs in the RFP: prefixes used by at least three distinct IDs (FR-01, NFR-03, ISS-02, ...). Each prefix is
    /// classified as requirement or issue / risk (DR-10): by the prefix itself, else by where its IDs are defined (sheet
    /// name, heading or ID column of the rows they key: "Current issues", "Risiken", ...).
    /// </summary>
    public static List<ScannedId> ScanIds(IEnumerable<ProjectFile> rfp)
    {
        var found = new List<(string Id, string Prefix, string Line)>();
        var votes = new Dictionary<string, int>();   // prefix → +1 per row keyed in an issue context, -1 per row in a requirement context
        foreach (var f in rfp)
        {
            var heading = "";
            foreach (var raw in f.Text.Split('\n'))
            {
                var line = raw.Trim();
                if (line.StartsWith('#')) heading = line;
                foreach (Match m in IdRx().Matches(line))
                    if (found.All(x => x.Id != m.Value)) found.Add((m.Value, m.Groups[1].Value, line));

                // Rows keyed by an ID: a spreadsheet row whose first cell is the ID, or a table row / bullet / line starting with it.
                string? prefix = null, context = null;
                if (SheetRowRx().Match(line) is { Success: true } row)
                {
                    if (IdRx().Match(row.Groups[3].Value) is { Success: true } rid && rid.Length == row.Groups[3].Value.Length)
                        (prefix, context) = (rid.Groups[1].Value, $"{row.Groups[1].Value} | {row.Groups[2].Value}");
                }
                else if (IdRx().Match(line.TrimStart('|', '-', '*', ' ')) is { Success: true, Index: 0 } lead)
                    (prefix, context) = (lead.Groups[1].Value, heading);
                if (prefix is null || string.IsNullOrEmpty(context)) continue;
                var issue = IssueWordRx().IsMatch(context);
                var req = RequirementWordRx().IsMatch(context);
                if (issue != req) votes[prefix] = votes.GetValueOrDefault(prefix) + (issue ? 1 : -1);
            }
        }
        var prefixes = found.GroupBy(x => x.Prefix).Where(g => g.Count() >= 3).Select(g => g.Key).ToHashSet();
        string KindOf(string prefix) => IssuePrefixes.Contains(prefix) ? "issue"
            : RequirementPrefixes.Contains(prefix) ? "requirement"
            : votes.GetValueOrDefault(prefix) switch { > 0 => "issue", < 0 => "requirement", _ => "unclear" };
        return found.Where(x => prefixes.Contains(x.Prefix)).Select(x => new ScannedId(x.Id, x.Prefix, x.Line, KindOf(x.Prefix))).ToList();
    }

    public async Task<RfpBrief?> BriefAsync(KnowledgeContext ctx, CancellationToken ct)
    {
        if (ctx.RfpFiles.Count == 0) return null;
        var scanned = ScanIds(ctx.RfpFiles);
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
        sb.AppendLine($"Language for the brief and proposal: {SectionDrafter.ResolveLanguage(ctx)}.");
        var scannedReqs = scanned.Where(x => !x.IsIssue).Select(x => x.Id).ToList();
        var scannedIssues = scanned.Where(x => x.IsIssue).Select(x => x.Id).ToList();
        if (scannedReqs.Count > 0) sb.AppendLine($"The engine found {scannedReqs.Count} requirement IDs in the RFP: {string.Join(", ", scannedReqs)}. Every one must be in requirements" +
                                                 (scanned.Any(x => x.Kind == "unclear") ? " (unless it is clearly an entry of an issue / risk list; then it goes in issues)." : "."));
        else sb.AppendLine("The RFP has no explicit requirement IDs (like FR-01). Extract the concrete functional, technical, integration, security, delivery and SLA requirements from the RFP text and assign sequential IDs REQ-01, REQ-02, ... (up to 25).");
        if (scannedIssues.Count > 0) sb.AppendLine($"The engine found {scannedIssues.Count} IDs of the client's issue / risk lists: {string.Join(", ", scannedIssues)}. Every one must be in issues, not in requirements.");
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

    private static RfpBrief Validate(JsonElement a, string rfpText, List<ScannedId> scanned, List<string> errors, bool final)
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

        var allowSyntheticReqIds = scanned.All(x => x.IsIssue);
        if (a.TryGetProperty("requirements", out var reqs) && reqs.ValueKind == JsonValueKind.Array)
            foreach (var r in reqs.EnumerateArray())
            {
                var id = AgentLoop.Str(r, "id").Trim();
                if (id.Length == 0) continue;
                var syntheticOk = allowSyntheticReqIds && Regex.IsMatch(id, @"^REQ-\d{2,3}$");
                if (!syntheticOk && !rfpText.Contains(id, StringComparison.Ordinal)) { errors.Add($"requirement ID '{id}' does not appear in the RFP; use IDs exactly as written"); continue; }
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
        if (a.TryGetProperty("issues", out var iss) && iss.ValueKind == JsonValueKind.Array)
            foreach (var r in iss.EnumerateArray())
            {
                var id = AgentLoop.Str(r, "id").Trim();
                if (id.Length == 0) continue;
                if (!rfpText.Contains(id, StringComparison.Ordinal)) { errors.Add($"issue ID '{id}' does not appear in the RFP; use IDs exactly as written"); continue; }
                if (b.Issues.Any(x => x.Id == id)) { errors.Add($"issue '{id}' listed twice"); continue; }
                if (b.Requirements.Any(x => x.Id == id)) { errors.Add($"'{id}' is listed both in requirements and in issues; it belongs in exactly one"); continue; }
                var kind = AgentLoop.Str(r, "kind").Trim().ToLowerInvariant();
                b.Issues.Add(new BriefIssue { Id = id, Kind = kind is "issue" or "risk" ? kind : "other", Text = AgentLoop.Str(r, "text").Trim() });
            }

        // DR-10: entries of issue / risk lists are not requirements (and requirements cannot be parked as issues).
        var kindById = scanned.ToDictionary(x => x.Id, x => x.Kind);
        bool IssueById(string id) => kindById.TryGetValue(id, out var k) ? k == "issue" : IsIssuePrefix(PrefixOf(id));
        bool RequirementById(string id) => kindById.TryGetValue(id, out var k) ? k == "requirement" : IsRequirementPrefix(PrefixOf(id));
        var misfiledReqs = b.Requirements.Where(r => IssueById(r.Id)).ToList();
        if (misfiledReqs.Count > 0)
        {
            errors.Add($"these IDs are entries of the client's issue / risk lists, not requirements; move them to issues: {string.Join(", ", misfiledReqs.Select(r => r.Id))}");
            if (final)
                foreach (var r in misfiledReqs)
                {
                    b.Requirements.Remove(r);
                    b.Issues.Add(new BriefIssue { Id = r.Id, Kind = IssueWordRx().Match(r.Category + " " + r.Text) is { Success: true } w && w.Value.StartsWith("ris", StringComparison.OrdinalIgnoreCase) ? "risk" : "issue", Text = r.Text });
                }
        }
        var misfiledIssues = b.Issues.Where(i => RequirementById(i.Id)).ToList();
        if (misfiledIssues.Count > 0)
        {
            errors.Add($"these IDs are requirements of the RFP, not issues; move them to requirements: {string.Join(", ", misfiledIssues.Select(i => i.Id))}");
            if (final)
                foreach (var i in misfiledIssues)
                {
                    b.Issues.Remove(i);
                    var line = scanned.FirstOrDefault(x => x.Id == i.Id)?.Line ?? "";
                    b.Requirements.Add(new BriefRequirement { Id = i.Id, Priority = PriorityIn(line), Text = i.Text });
                }
        }

        var missing = scanned.Where(s => b.Requirements.All(r => r.Id != s.Id) && b.Issues.All(i => i.Id != s.Id)).ToList();
        var missingReqs = missing.Where(m => !m.IsIssue).ToList();
        var missingIssues = missing.Where(m => m.IsIssue).ToList();
        if (missingReqs.Count > 0) errors.Add($"these requirement IDs are in the RFP but not in requirements: {string.Join(", ", missingReqs.Select(m => m.Id))}");
        if (missingIssues.Count > 0) errors.Add($"these issue / risk IDs are in the RFP but not in issues: {string.Join(", ", missingIssues.Select(m => m.Id))}");
        if (final)   // deterministic fallback: take the RFP line as it is
            foreach (var m in missing)
            {
                var text = EventWriter.Trim(m.Line.Replace("|", " ").Trim(), 200);
                if (m.IsIssue) b.Issues.Add(new BriefIssue { Id = m.Id, Kind = "issue", Text = text });
                else b.Requirements.Add(new BriefRequirement { Id = m.Id, Priority = PriorityIn(m.Line), Text = text });
            }
        int Order(string id) => scanned.FindIndex(s => s.Id == id) is var i && i >= 0 ? i : int.MaxValue;
        b.Requirements = b.Requirements.OrderBy(r => Order(r.Id)).ToList();
        b.Issues = b.Issues.OrderBy(i => Order(i.Id)).ToList();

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
        b.Version = RfpBrief.CurrentVersion;
        return b;
    }

    private static string PriorityIn(string line)
        => line.Contains("MUST") ? "MUST" : line.Contains("SHOULD") ? "SHOULD" : line.Contains("COULD") ? "COULD" : "unknown";
}
