using System.Text;
using System.Text.Json;
using NoClue.Api.Data;

namespace NoClue.Api.Agents;

/// <summary>The outline proposal: sections in order, and what the RFP asks to be submitted with the section that covers it.</summary>
public sealed class OutlinePlan
{
    public List<PlannedSection> Sections { get; set; } = [];
    public List<RequestedPart> RequestedParts { get; set; } = [];
    public string Notes { get; set; } = "";
    /// <summary>Page limit of the whole written proposal when the RFP sets one.</summary>
    public int? PageLimit { get; set; }
    public string? Instructions { get; set; }
    /// <summary>Kind of tender as the agent classified it (<see cref="Data.TenderType"/>) and why.</summary>
    public string? TenderType { get; set; }
    public string? TenderTypeReason { get; set; }
    /// <summary>The outline template this plan started from (null = generic default) and who chose it: "bid manager" | "agent".</summary>
    public string? TemplateKey { get; set; }
    public string? TemplateTitle { get; set; }
    public string? TemplateChosenBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public string ToJson() => JsonSerializer.Serialize(this, Json);
    public static OutlinePlan? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<OutlinePlan>(json, Json); }
        catch (JsonException) { return null; }
    }
}

public sealed class PlannedSection
{
    public string Type { get; set; } = "";
    public string Title { get; set; } = "";
    public string Reason { get; set; } = "";
    public string? RfpRef { get; set; }
    public string? Instructions { get; set; }
    public List<string> CoversCriteria { get; set; } = [];
    public string Form { get; set; } = OutputForm.Document;
    public int? Pages { get; set; }
    public int? Minutes { get; set; }
    /// <summary>What this client explicitly asks to see in this part beyond the type's checklist.</summary>
    public List<PlannedItem> Checklist { get; set; } = [];
    public int? SectionId { get; set; }   // set when applied
}

public sealed class PlannedItem
{
    public string Text { get; set; } = "";
    public int Weight { get; set; } = 1;
}

public sealed class RequestedPart
{
    public string Part { get; set; } = "";
    public string? RfpRef { get; set; }
    public int SectionIndex { get; set; } = -1;   // index into Sections, -1 = not covered
    public string? Note { get; set; }
    public int? SectionId { get; set; }           // set when applied
}

/// <summary>Outline profile: proposes the structure of this proposal from the RFP. Terminal tool: submit_outline.</summary>
public sealed class OutlinePlanner(AgentLoop loop)
{
    private const string SystemPrompt = """
You are the Proposal Manager bid strategist. You decide the structure (outline) of ONE proposal that answers a customer RFP, so that
it mirrors exactly what this client asks to receive and how they evaluate it. Different clients need different proposals.

Rules
- Precedence of what shapes the outline: (1) what the RFP prescribes; (2) the bid manager's instructions and edits;
  (3) the TEMPLATE for this kind of tender (our proven outline, given below); (4) the generic default of the library.
- Start from what the RFP prescribes: required documents, chapters, forms, presentation or workshop agenda, page or time
  limits, the order the client wants. If the RFP prescribes a structure, follow its order and use the client's own titles
  (in the language of the RFP), even where the template differs. Otherwise use a clear structure that serves the
  evaluation criteria.
- Template: where the RFP prescribes nothing, start from the template's parts, order, forms, instructions and checklist
  items (titles and texts in the language of the RFP). Drop template parts this client does not need and add parts the
  RFP asks for that the template lacks. Never copy a template's budget unless the RFP sets the same limit.
- tenderType: classify this tender: "formal-rfp" (formal / public tender: prescribed documents and forms, qualification
  criteria, weighted evaluation), "invitation-workshop" (private invitation decided in a workshop, presentation or
  pitch), "rfi" (prequalification or request for information, no binding offer yet), "framework" (multi-year framework
  agreement: call-offs, rate card, capacity), "other". tenderTypeReason: one sentence citing the RFP.
- template: the key of the template you started from: the bid manager's chosen template when one is given; otherwise the
  template whose tender type matches yours (a saved template when it fits this client better than the built-in one);
  omit it when none fits, then the generic default is the base.
- Build each part from a section type of the library (given below). Use each standard type at most once. Use type
  "custom" (several allowed) for a part no type covers; then "instructions" must say what it contains.
- Leave out types the client does not need (e.g. no legal remarks when the RFP has no contract terms; no demo when no demo
  is asked for). Do not add parts the client did not ask for unless they are needed to win (e.g. an executive summary).
- title: the client-facing title. reason: one sentence why this part is in the proposal, citing the RFP. rfpRef: the RFP
  point it answers (section number, page, annex or agenda item). instructions: scope, length, format and focus for the
  writer when the RFP or the bid manager's instructions say something specific (e.g. "max. 2 pages", "as slides for the
  30-minute agenda item", "pilot scope only"); omit when there is nothing specific.
- coversCriteria: the IDs of the evaluation criteria (C1, C2, ...) this part earns points for. Every criterion must be
  covered by at least one part.
- form: "slides" when the client wants this part presented (workshop, presentation, pitch, agenda item with a time slot),
  otherwise "document" (written proposal, offer, forms). A workshop tender usually has most parts as slides and the
  formal documents (offer, contract papers, compliance answers, company data) as document.
- No parts for agenda items without vendor content (breaks, lunch, client-led internal discussion); mention them in
  notes instead.
- pages / minutes: the length budget of this part when the RFP (or the bid manager) sets one: pages for a document part
  ("max. 2 pages"), minutes for a presented part (agenda slot 10:30–11:00 → 30). Omit when nothing is set; never guess.
  When several parts share one agenda slot, split its minutes between them (their sum equals the slot). Never give a
  part the length of the whole event; the minutes of all parts together must fit the presentation time.
- pageLimit: the page limit of the whole written proposal when the RFP sets one; omit otherwise.
- checklist: the concrete things THIS client explicitly asks to see in this part that the type's standard checklist
  (shown in the library) does not already name, e.g. "Umsatz 2024 und 2025", "Partner status Microsoft / Qlik / Theobald",
  "CV of the security lead with Czech language", "fixed monthly support fee for 24 months". Short, specific, in the
  language of the RFP, at most 6 per part; weight 2 for pass/fail or explicitly mandatory items, else 1. Leave it empty
  when the standard checklist already covers what the client asks.
- requestedParts: EVERY item the RFP asks to be submitted, presented or answered (documents, data, forms, agenda points,
  annexes), each with the index (0-based) of the part that covers it, or -1 and a note when we deliberately do not cover it.
- The bid manager's instructions (if given) win over everything except the client's mandatory requirements; when they
  conflict with a mandatory requirement, follow the requirement and say so in notes.
- notes: two or three sentences for the bid manager: the shape of this proposal, which template it starts from and
  where the RFP made you deviate from it, and anything to decide.
Then call submit_outline once.
""";

    private const string Schema = """
{"type":"object","properties":{
 "sections":{"type":"array","items":{"type":"object","properties":{
   "type":{"type":"string","description":"section type key from the library"},
   "title":{"type":"string"},"reason":{"type":"string"},"rfpRef":{"type":"string"},"instructions":{"type":"string"},
   "form":{"type":"string","enum":["document","slides"]},
   "pages":{"type":"integer"},"minutes":{"type":"integer"},
   "coversCriteria":{"type":"array","items":{"type":"string"}},
   "checklist":{"type":"array","items":{"type":"object","properties":{"text":{"type":"string"},"weight":{"type":"integer"}},"required":["text"]}}},
   "required":["type","title","reason"]}},
 "requestedParts":{"type":"array","items":{"type":"object","properties":{
   "part":{"type":"string"},"rfpRef":{"type":"string"},"sectionIndex":{"type":"integer"},"note":{"type":"string"}},
   "required":["part","sectionIndex"]}},
 "notes":{"type":"string"},
 "pageLimit":{"type":"integer"},
 "tenderType":{"type":"string","enum":["formal-rfp","invitation-workshop","rfi","framework","other"]},
 "tenderTypeReason":{"type":"string"},
 "template":{"type":"string","description":"key of the template the outline starts from; omit for the generic default"}},
 "required":["sections","requestedParts","notes","tenderType"]}
""";

    /// <param name="templates">Templates the agent may start from (all, or only the one the bid manager chose).</param>
    /// <param name="chosen">The template the bid manager chose (null = the agent picks one for the tender type).</param>
    /// <param name="previousTemplate">Template key of the previous proposal (kept unless the tender type differs).</param>
    public async Task<OutlinePlan?> PlanAsync(KnowledgeContext ctx, RfpBrief? brief, List<SectionConfig> library, List<Section> current,
        string? instructions, List<OutlineTemplate> templates, OutlineTemplate? chosen, string? previousTemplate, CancellationToken ct)
    {
        if (chosen is not null) templates = [chosen];
        var criteria = brief?.EvaluationCriteria ?? [];
        OutlinePlan? result = null;
        var profile = new AgentProfile
        {
            Name = "outline-planner",
            SystemPrompt = SystemPrompt,
            Tools = [SharedTools.ReadRfp(ctx)],
            TerminalTool = "submit_outline",
            TerminalDescription = "Submit the outline of this proposal. Ends the run.",
            TerminalSchema = Schema,
            MaxTurns = 8,
            ReasoningEffort = "medium",
            OnTerminal = (args, attempt) =>
            {
                var errors = new List<string>();
                var plan = Validate(args, library, criteria, errors);
                ValidateTemplate(args, plan, templates, chosen, errors);
                if (errors.Count > 0 && attempt == 1) return Task.FromResult<string?>(string.Join("\n", errors.Select(e => "- " + e)));
                if (plan.Sections.Count == 0) return Task.FromResult<string?>("- sections must not be empty");
                plan.Instructions = instructions;
                result = plan;
                return Task.FromResult<string?>(null);
            },
        };

        var sb = new StringBuilder();
        var p = ctx.Project;
        sb.AppendLine($"Project: {p.Name} for customer {p.Customer}" + (p.Deadline is { } d ? $", submission deadline {d:yyyy-MM-dd}." : "."));
        var rfpText = string.Join("\n", ctx.RfpFiles.Select(f => f.Text));
        sb.AppendLine($"Language of the RFP: {SectionDrafter.DetectLanguage(rfpText)}.");
        sb.AppendLine();
        sb.AppendLine("Section library (type key · title · what it is for · in the generic default · standard checklist):");
        foreach (var c in library)
            sb.AppendLine($"- {c.Key} · {c.Title} · {c.Summary} · {(c.DefaultIncluded ? "default" : "optional")} · checklist: {string.Join("; ", c.Checklist.Select(i => i.Text))}");
        sb.AppendLine();
        if (criteria.Count > 0)
        {
            sb.AppendLine("Evaluation criteria (cover each with at least one part):");
            for (var i = 0; i < criteria.Count; i++) sb.AppendLine($"- C{i + 1}: {criteria[i].Criterion}{(criteria[i].WeightPct is { } w ? $" ({w:0.#} %)" : "")}");
            sb.AppendLine();
        }
        var edited = current.Where(s => s.Origin == SectionOrigin.User).ToList();
        if (edited.Count > 0)
        {
            sb.AppendLine("Parts the bid manager already added or changed (keep them unless the instructions say otherwise):");
            foreach (var s in edited) sb.AppendLine($"- {s.ConfigKey} · \"{s.Title}\" · {(s.Included ? "included" : "excluded")}{(string.IsNullOrWhiteSpace(s.Instructions) ? "" : " · " + s.Instructions)}");
            sb.AppendLine();
        }
        // Re-proposal: keep the outline stable; change only what new instructions or new RFP files require.
        var proposedBefore = current.Where(s => s.Included && s.Origin is not (SectionOrigin.Default or SectionOrigin.Template)).OrderBy(s => s.Order).ToList();
        // The bid manager switched to another template since the last proposal: rebuild from it instead of keeping the outline.
        var switched = chosen is not null && proposedBefore.Count > 0 && previousTemplate != chosen.Key;
        if (proposedBefore.Count > 0)
        {
            sb.AppendLine(switched
                ? $"CURRENT OUTLINE (proposed earlier from {(previousTemplate is null ? "no template" : $"template \"{previousTemplate}\"")}). The bid manager has " +
                  "switched to another template: rebuild the outline from the new template, keep parts the RFP prescribes and titles experts can keep. Say what you changed in notes:"
                : "CURRENT OUTLINE (proposed earlier; experts may already work on it). Keep it — same parts, order, titles, forms and " +
                  "checklist texts — and change only what the bid manager's instructions or RFP content it misses require. Say what you changed in notes:");
            foreach (var s in proposedBefore)
                sb.AppendLine($"- {s.ConfigKey} · \"{s.Title}\" · {s.OutputForm}{(Budget.Label(s) is { } bl ? " · " + bl : "")}{(s.RfpRef is null ? "" : " · " + s.RfpRef)}" +
                              (s.ExtraChecklist.Count == 0 ? "" : " · checklist: " + string.Join("; ", s.ExtraChecklist.Select(i => (i.Weight > 1 ? "!" : "") + i.Text))));
            sb.AppendLine();
        }
        sb.AppendLine(string.IsNullOrWhiteSpace(instructions) ? "The bid manager gave no instructions." : $"INSTRUCTIONS of the bid manager: {instructions}");
        sb.AppendLine();
        if (chosen is not null)
            sb.AppendLine($"TEMPLATE chosen by the bid manager (start from it; template = \"{chosen.Key}\"):\n{Templates.Format(chosen)}");
        else if (templates.Count > 0)
        {
            sb.AppendLine("TEMPLATES per tender type (classify the tender, then start from the matching one):");
            foreach (var t in templates) sb.AppendLine(Templates.Format(t));
            if (previousTemplate is not null && templates.Any(t => t.Key == previousTemplate))
                sb.AppendLine($"The previous proposal started from template \"{previousTemplate}\"; keep it unless the tender type is clearly different.");
        }
        else sb.AppendLine("No templates exist; the generic default is the base.");
        sb.AppendLine();
        if (brief is not null) sb.AppendLine("RFP brief:\n" + brief.Format());
        var budget = 30000;
        foreach (var f in ctx.RfpFiles)
        {
            var text = f.Text.Length <= budget ? f.Text : f.Text[..budget] + "\n[... truncated, use read_rfp to search the rest ...]";
            budget = Math.Max(0, budget - text.Length);
            sb.AppendLine($"RFP file \"{f.FileName}\":\n<<<\n{text}\n>>>");
            if (budget == 0) break;
        }

        var messages = new List<LlmMessage> { new("system", SystemPrompt), new("user", sb.ToString()) };
        var run = await loop.RunAsync(profile, messages, p.Id, null, "Outline", ct);
        return run.Finished ? result : null;
    }

    /// <summary>A positive integer property (also accepted as a numeric string), null when missing, zero or above max.</summary>
    internal static int? PositiveInt(JsonElement el, string name, int max)
    {
        if (!el.TryGetProperty(name, out var v)) return null;
        int n;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out n)) { }
        else if (v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), out n)) { }
        else return null;
        return n > 0 && n <= max ? n : null;
    }

    /// <summary>Tender type and template of the plan: the bid manager's template wins; an unknown template key is an error.</summary>
    private static void ValidateTemplate(JsonElement a, OutlinePlan plan, List<OutlineTemplate> templates, OutlineTemplate? chosen, List<string> errors)
    {
        plan.TenderType = Data.TenderType.Normalize(AgentLoop.Str(a, "tenderType")) ?? Data.TenderType.Other;
        plan.TenderTypeReason = AgentLoop.Str(a, "tenderTypeReason").Trim() is { Length: > 0 } r ? r : null;
        var key = AgentLoop.Str(a, "template").Trim();
        var t = chosen ?? templates.FirstOrDefault(x => x.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (chosen is null && key.Length > 0 && t is null)
            errors.Add($"unknown template '{key}'; use one of: {string.Join(", ", templates.Select(x => x.Key))} or omit it");
        plan.TemplateKey = t?.Key;
        plan.TemplateTitle = t?.Title;
        plan.TemplateChosenBy = t is null ? null : chosen is not null ? "bid manager" : "agent";
    }

    private static OutlinePlan Validate(JsonElement a, List<SectionConfig> library, List<BriefCriterion> criteria, List<string> errors)
    {
        var plan = new OutlinePlan { Notes = AgentLoop.Str(a, "notes").Trim(), PageLimit = PositiveInt(a, "pageLimit", 2000) };
        if (a.TryGetProperty("sections", out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var el in arr.EnumerateArray())
            {
                var type = AgentLoop.Str(el, "type").Trim();
                var cfg = library.FirstOrDefault(c => c.Key.Equals(type, StringComparison.OrdinalIgnoreCase));
                if (cfg is null) { errors.Add($"unknown section type '{type}'"); continue; }
                if (cfg.Key != Outline.CustomKey && plan.Sections.Any(s => s.Type == cfg.Key)) { errors.Add($"type '{cfg.Key}' used twice; use it once or use custom"); continue; }
                var ps = new PlannedSection
                {
                    Type = cfg.Key,
                    Title = AgentLoop.Str(el, "title").Trim() is { Length: > 0 } t ? t : cfg.Title,
                    Reason = AgentLoop.Str(el, "reason").Trim(),
                    RfpRef = AgentLoop.Str(el, "rfpRef").Trim() is { Length: > 0 } r ? r : null,
                    Instructions = AgentLoop.Str(el, "instructions").Trim() is { Length: > 0 } ins ? ins : null,
                    Form = OutputForm.Normalize(AgentLoop.Str(el, "form")),
                    Pages = PositiveInt(el, "pages", 500),
                    Minutes = PositiveInt(el, "minutes", 600),
                };
                if (el.TryGetProperty("coversCriteria", out var cc) && cc.ValueKind == JsonValueKind.Array)
                    ps.CoversCriteria = cc.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!.Trim().ToUpperInvariant()).ToList();
                if (el.TryGetProperty("checklist", out var cl) && cl.ValueKind == JsonValueKind.Array)
                    foreach (var it in cl.EnumerateArray())
                    {
                        var text = it.ValueKind == JsonValueKind.String ? it.GetString() ?? "" : AgentLoop.Str(it, "text");
                        if (string.IsNullOrWhiteSpace(text)) continue;
                        if (ps.Checklist.Count >= 6) { errors.Add($"part '{ps.Title}': at most 6 checklist items"); break; }
                        var w = it.ValueKind == JsonValueKind.Object && it.TryGetProperty("weight", out var wv) && wv.ValueKind == JsonValueKind.Number ? wv.GetInt32() : 1;
                        text = text.Trim();
                        if (text.StartsWith('!')) { text = text.TrimStart('!').Trim(); w = 2; }   // the "!" marker of the current outline listing
                        ps.Checklist.Add(new PlannedItem { Text = text, Weight = Math.Clamp(w, 1, 2) });
                    }
                if (cfg.Key == Outline.CustomKey && ps.Instructions is null) errors.Add($"custom part '{ps.Title}' needs instructions saying what it contains");
                if (ps.Reason.Length == 0) errors.Add($"part '{ps.Title}' needs a reason");
                plan.Sections.Add(ps);
            }
        else errors.Add("sections must be an array");

        for (var i = 0; i < criteria.Count; i++)
        {
            var id = $"C{i + 1}";
            if (plan.Sections.All(s => !s.CoversCriteria.Contains(id))) errors.Add($"evaluation criterion {id} ({criteria[i].Criterion}) is covered by no part");
        }

        if (a.TryGetProperty("requestedParts", out var rp) && rp.ValueKind == JsonValueKind.Array)
            foreach (var el in rp.EnumerateArray())
            {
                var part = AgentLoop.Str(el, "part").Trim();
                if (part.Length == 0) continue;
                var idx = el.TryGetProperty("sectionIndex", out var iv) && iv.ValueKind == JsonValueKind.Number ? iv.GetInt32() : -1;
                var note = AgentLoop.Str(el, "note").Trim();
                if (idx >= plan.Sections.Count || idx < -1) { errors.Add($"requested part '{part}': sectionIndex {idx} is out of range"); idx = -1; }
                if (idx == -1 && note.Length == 0) errors.Add($"requested part '{part}' is not covered; cover it or give a note why not");
                plan.RequestedParts.Add(new RequestedPart { Part = part, RfpRef = AgentLoop.Str(el, "rfpRef").Trim() is { Length: > 0 } r ? r : null, SectionIndex = idx, Note = note.Length > 0 ? note : null });
            }
        return plan;
    }
}
