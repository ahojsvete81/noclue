using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NoClue.Api.Data;

namespace NoClue.Api.Agents;

public sealed record DraftResult(string Content, List<SectionItem> Items, List<SectionQuestion> Questions, int Turns, List<string> Downgrades)
{
    /// <summary>Requirement coverage of the compliance matrix in this section (DR-02); null when the section has none.</summary>
    public ComplianceCheck.Summary? Coverage { get; init; }
    /// <summary>Question forms (W3): what the engine changed, suggestions dropped for lacking a source, merged and left-out questions.</summary>
    public List<string> QuestionNotes { get; init; } = [];
    public List<string> DroppedSuggestions { get; init; } = [];
    public int MergedQuestions { get; init; }
    public List<SectionQuestion> LeftOutQuestions { get; init; } = [];
}

/// <summary>Drafter profile: drafts one section and rates its checklist. Terminal tool: submit_section.</summary>
public sealed class SectionDrafter(AgentLoop loop, EventWriter events)
{
    public static readonly string SystemPrompt = """
You are the Proposal Manager drafting agent of a bid team. You draft ONE section of a proposal that answers a customer RFP,
and you rate every checklist item of that section honestly.

Ground rules
- Write only from the RFP, the company knowledge base and uploaded materials (given below or reached through your tools).
  Never invent facts, numbers, prices, rates, dates, names, customers, certificates or references.
- Rate each checklist item:
  - "sourced": what you wrote for it is backed by a source you cite: kind "rfp" or "material" with a verbatim quote,
    kind "kb_document" / "kb_project" with the ref exactly as shown (e.g. "kb_document:7"), kind "expert" with "expert:<id>"
    for a person from the knowledge base (or quoting an expert's answer verbatim).
  - "drafted": you wrote something reasonable but no source backs it (generic method text, your own wording). It needs the expert's check.
  - "missing": you have nothing reliable to write from. Then add a concrete question for the expert (who / what / how much / which),
    linked to the item key. Every missing item needs at least one question.
- Quotes for rfp/material sources: copy one contiguous passage verbatim from the tool output or the RFP text below,
  at most ~250 characters, no ellipsis, no page markers. A quote that is not literally in the file is rejected.
- Do not use knowledge-base documents marked EXPIRED or NOT APPROVED as proof, and do not present projects marked
  "NOT approved for quoting" as customer references.
- Computed sections (team, commercial) must not invent prices, rates, effort, totals or people. Use rate cards / documents
  from search_knowledge and the matched experts listed in the task; anything you cannot derive from them stays "missing" with a question.
- Content: markdown for the body of this section only (no top-level title, the app adds it), in the target proposal language
  as stated in the task (not the language of people's names). Proposal tone, concise, structured with short headings or bullets.
  - Client-ready prose ONLY: NEVER put internal notes, HTML comments (<!-- ... -->), approval matrices ("Internal – not for
    submission"), CFO sign-off rules, internal rate-card expiry dates, or meta-commentary about our own knowledge base
    ("no comparable plan was found in our documents", "available company documents confirm we hold no ISO certificate")
    into the section content. All internal gaps and approval checks belong in `questions`, never in `content`.
  - Do not clutter client-facing prose with raw inline bracket citations like `[RFP p. 1–3]` or `(RFP p. 2)`; cite sources
    in `items[].sources` instead.
  - Translate EVERY heading, subheading, table header and section cross-reference into the target proposal language (never
    leave English headings such as "In scope", "Out of scope", "at a glance" or "Legal remarks" inside a Czech or German
    proposal).
  - Match the currency and legal framework of the RFP (e.g. CZK / Kč and Czech public procurement rules for a Czech public
    tender — never hardcode EUR or Swiss governing law when the RFP is in CZK / Czech public law).
  - Where information is missing, write a visible placeholder like **[TBD: what is needed]** instead of guessing. When a
    whole block lacks source data (e.g. missing references, missing price inputs, unselected product), write ONE concise,
    actionable **[TBD: ...]** placeholder instead of filling dozens of empty table cells with repeated **[TBD]** markers.
- Questions are for our internal expert, in the language of the RFP, short and answerable, one fact or decision each.
  Ask them for missing items (required) and for drafted items where one fact would make them sourced. Do not ask to
  "confirm" sourced items; the expert approves those in the app. At most 5 per section, the most important first.
  Prefer closed forms (see "Question form" below).
- Never state a readiness percentage.
- Figures in the content: every number, amount, percentage, date and requirement ID must come from a source (RFP,
  knowledge base, materials, expert answers, the sections this one builds on). The engine checks this deterministically.
  A figure you calculated (a sum, a monthly fee x 24) goes into derivedFigures with the arithmetic over source numbers.
  Anything else you cannot source is a decision for the expert: write **[TBD: what is needed]** instead of a number.
  Relative timing ("month 3", "4 weeks after kick-off") is fine when the source gives no dates.
- RFP brief: when the task contains one, use its requirement IDs exactly and give each evaluation criterion the weight
  the client gives it (strongest proof where the weight is highest). Respect its submission rules and constraints.
- Winning sections: when the task contains examples of sections we won, shape this section like them (order of arguments,
  headings, proof per claim, closing elements, tone) while keeping every part the playbook requires; add the parts of the
  example the playbook does not forbid. They are about other clients and are never a source: no fact, figure, name or
  claim comes from them.

Section playbook: when the task contains a "Section playbook", follow it for the output structure, where to look,
how to rate each item and which questions to ask. It never overrides the ground rules above.
Decision items (listed in the task) are positions Ardelin takes (prices, legal stance, named people, committed dates):
an RFP quote alone only proves what the client asks, so such an item is "sourced" only with a kb_document / kb_project,
material or expert source; otherwise rate it "drafted" and ask the expert for the decision.

%QUESTION_FORM%
Work plan: read the RFP passages relevant to this section (read_rfp), search the knowledge base (search_knowledge) for what
the checklist needs, use get_section for sections this one builds on, then call submit_section once with all checklist items,
the content and the questions. Be efficient: a handful of targeted tool calls, not dozens.
""".Replace("%QUESTION_FORM%", QuestionForms.PromptRules);

    private static readonly string SubmitSchema = """
{"type":"object","properties":{
 "items":{"type":"array","description":"Every checklist key exactly once.","items":{"type":"object","properties":{
   "key":{"type":"string"},
   "state":{"type":"string","enum":["missing","drafted","sourced"]},
   "note":{"type":"string","description":"One sentence: what was found, or what is missing."},
   "sources":{"type":"array","items":{"type":"object","properties":{
     "kind":{"type":"string","enum":["rfp","material","kb_document","kb_project","expert"]},
     "ref":{"type":"string","description":"e.g. kb_document:7, kb_project:3, material:12, expert:4, or the RFP file name with page"},
     "quote":{"type":"string","description":"Verbatim excerpt (required for rfp and material)"}},"required":["kind","ref"]}}},
   "required":["key","state","note"]}},
 "content":{"type":"string","description":"Markdown body of the section."},
 "questions":{"type":"array","description":"At most 5, most important first, one fact each.","items":{"type":"object","properties":{
   "text":{"type":"string"},"itemKey":{"type":"string","description":"checklist key the answer fills"},
   %QUESTION_FORM%},"required":["text","kind"]}},
 "derivedFigures":{"type":"array","description":"Figures in the content you calculated from source numbers.","items":{"type":"object","properties":{
   "value":{"type":"string","description":"the figure as it appears in the content, e.g. 1350000"},
   "expression":{"type":"string","description":"arithmetic over plain source numbers, e.g. 450000 + 520000 + 380000 or 12500 * 24"}},"required":["value","expression"]}},
 "complianceEvidence":{"type":"array","description":"Only with a compliance matrix: for every MUST requirement marked Full, what proves we meet it.","items":{"type":"object","properties":{
   "id":{"type":"string","description":"requirement ID as in the matrix"},
   "sources":{"type":"array","items":{"type":"object","properties":{
     "kind":{"type":"string","enum":["material","kb_document","kb_project","expert"]},
     "ref":{"type":"string"},"quote":{"type":"string","description":"verbatim (required for material and expert)"}},"required":["kind","ref"]}}},"required":["id","sources"]}}},
 "required":["items","content","questions"]}
""".Replace("%QUESTION_FORM%", QuestionForms.FormProperties);

    public sealed class DraftInput
    {
        public required Section Section { get; init; }
        public required SectionConfig Config { get; init; }
        public required KnowledgeContext Ctx { get; init; }
        public required NoClueDb Db { get; init; }
        public Expert? Owner { get; init; }
        public List<Expert> Backups { get; init; } = [];
        /// <summary>Owners of all sections of the project (for team / commercial).</summary>
        public List<(string Section, Expert? Owner)> AllOwners { get; init; } = [];
        public List<(string Key, string Title, string Content)> Dependencies { get; init; } = [];
        public bool IncludeExpertInput { get; init; }
        public Playbook? Playbook { get; init; }
        /// <summary>Titles of sections this one normally builds on that are not part of this proposal's outline.</summary>
        public List<string> MissingDependencies { get; init; } = [];
        /// <summary>The other parts of this proposal's outline: number, client-facing title, type, instructions.</summary>
        public List<(string Number, string Title, string Type, string? Instructions)> OutlineParts { get; init; } = [];
        /// <summary>This section holds the proposal's compliance matrix: every brief requirement needs a row (DR-02).</summary>
        public bool OwnsComplianceMatrix { get; init; }
    }

    public async Task<DraftResult> DraftAsync(DraftInput input, CancellationToken ct)
    {
        var s = input.Section;
        var cfg = input.Config;
        var ctx = input.Ctx;
        var sectionMaterials = ctx.Materials.Where(m => m.SectionId == s.Id).ToList();

        // Expert statements that may be cited as kind "expert" (answers, earlier expert sources).
        var expertTexts = new List<string>();
        if (input.IncludeExpertInput)
        {
            expertTexts.AddRange(s.Questions.Where(q => q.Status == "answered" && !string.IsNullOrWhiteSpace(q.Answer)).Select(q => q.Answer!));
            // a bare "yes" to a confirm question states the suggestion
            expertTexts.AddRange(s.Questions.Where(q => q.Status == "answered" && q.Answer is not null && QuestionForms.Statement(q) != q.Answer).Select(QuestionForms.Statement));
            expertTexts.AddRange(s.Items.SelectMany(i => i.Sources).Where(x => x.Kind == "expert" && x.Quote is not null).Select(x => x.Quote!));
        }

        var tools = new List<AgentTool>
        {
            SharedTools.SearchKnowledge(ctx, BoostTags(cfg, input.Playbook)),
            SharedTools.ReadRfp(ctx),
            new("get_section", "Read the current draft (content and item states) of another section of this proposal by its key.",
                """{"type":"object","properties":{"key":{"type":"string"}},"required":["key"]}""",
                async a =>
                {
                    var key = AgentLoop.Str(a, "key");
                    var other = await input.Db.Sections.AsNoTracking().FirstOrDefaultAsync(x => x.ProjectId == s.ProjectId && x.ConfigKey == key, ct);
                    if (other is null) return new ToolOutcome($"No section with key '{key}'.", "not found");
                    var items = string.Join("\n", other.Items.Select(i => $"- {i.Key}: {i.State}{(i.Note is null ? "" : " — " + i.Note)}"));
                    return new ToolOutcome($"Section {other.Number} {other.Title} (status {other.Status})\nItems:\n{items}\n\nContent:\n{(other.Content.Length == 0 ? "(empty)" : EventWriter.Trim(other.Content, 6000))}", $"{other.Content.Length} chars");
                }),
        };
        if (sectionMaterials.Count > 0) tools.Add(SharedTools.ReadMaterials(sectionMaterials));

        DraftResult? result = null;
        var language = ResolveLanguage(ctx);
        var corpus = FactCorpus(input, expertTexts);
        var brief = RfpBrief.FromJson(ctx.Project.RfpBrief);
        var criteriaWeight = QuestionForms.CriteriaWeight(ctx.Project, s.Id, brief);
        // Evidence for "Full" on MUST rows: expert sources must quote an answer verbatim (a bare expert id confirms nothing).
        var evidenceCheck = new GroundingCheck(ctx, expertTexts, s.Id, expertQuoteRequired: true);
        string? firstSubmit = null;   // what the coverage check sent back on the first submit (shown in the coverage event)
        var statusApproved = input.IncludeExpertInput && s.Items.Any(i => ComplianceCheck.StatusItemKeys.Contains(i.Key) && i.State == ItemState.Approved);
        var profile = new AgentProfile
        {
            Name = "drafter",
            SystemPrompt = SystemPrompt,
            Tools = tools,
            TerminalTool = "submit_section",
            TerminalDescription = "Submit the drafted section: every checklist item rated with sources, the markdown content and questions for the expert. Ends the run.",
            TerminalSchema = SubmitSchema,
            ReasoningEffort = "high",
            OnTerminal = (args, attempt) =>
            {
                var check = new GroundingCheck(ctx, expertTexts, s.Id, input.Playbook?.DecisionItems);
                var forms = new QuestionForms.Reader(ctx, new GroundingCheck(ctx, expertTexts, s.Id), KnownDates(ctx));
                var r = Normalize(args, cfg, check, forms, brief, criteriaWeight);

                // Requirement coverage of the compliance matrix (DR-02): missing rows, "Full" on MUST rows without evidence.
                var compliance = ComplianceCheck.Applies(brief) ? new ComplianceCheck(brief!, input.OwnsComplianceMatrix, statusApproved) : null;
                compliance?.Check(r.Content, args, evidenceCheck.CheckSource);
                if (compliance is not null) check.Errors.AddRange(compliance.Errors);
                if (attempt == 1) firstSubmit = compliance?.Findings();

                // Figures in the text: numbers, dates and requirement IDs need a source (or a declared calculation).
                var facts = new FactCheck(corpus, KnownDates(ctx));
                facts.AddDerived(args);
                var unsourced = facts.Check(r.Content);
                check.Errors.AddRange(facts.Errors);
                if (unsourced.Count > 0)
                    check.Errors.Add($"figures in content without a source: {FactCheck.Describe(unsourced)}. Cite where they come from, " +
                                     "declare calculations in derivedFigures, or replace them with **[TBD: ...]** and ask the expert");

                if (check.Errors.Count > 0 && attempt == 1)   // question-form notes ride along; they never force a round by themselves
                    return Task.FromResult<string?>(string.Join("\n", check.Errors.Concat(forms.Dropped.Concat(forms.Notes).Select(n => "question form: " + n)).Select(e => "- " + e)));
                ComplianceCheck.Summary? coverage = null;
                if (compliance is not null && (compliance.HasMatrix || input.OwnsComplianceMatrix))
                {
                    var (fixedContent, sum) = compliance.Apply(r.Content, language);
                    compliance.AdjustItems(r.Items, sum);
                    if (fixedContent != r.Content) unsourced = facts.Check(fixedContent);   // rows added from the brief are checked too
                    r = r with { Content = fixedContent };
                    coverage = sum with { FirstSubmit = attempt > 1 ? firstSubmit : null };
                }
                if (unsourced.Count > 0) r = r with { Content = FactCheck.Flag(r.Content, unsourced, language) };
                result = r with { Downgrades = check.Errors, Coverage = coverage };
                return Task.FromResult<string?>(null);
            },
        };

        // Winning sections of the same type: a pattern for structure and tone, never a source (DR-05).
        var examples = WinningSections.Nearest(ctx, s, cfg, language);
        if (examples.Count > 0)
            await events.WriteAsync(s.ProjectId, s.Id, "info", $"{s.Title} · writing pattern from winning sections: " +
                string.Join(", ", examples.Select(e => $"kb_document:{e.Id} \"{e.Title}\" ({WinningSections.Name(e.Language)})")));

        var messages = new List<LlmMessage> { new("system", SystemPrompt), new("user", BuildTask(input, sectionMaterials, examples, language)) };
        var run = await loop.RunAsync(profile, messages, s.ProjectId, s.Id, s.Title, ct);
        if (!run.Finished || result is null) throw new InvalidOperationException($"Drafter did not submit the section within {profile.MaxTurns} turns.");
        await QuestionEventAsync(s, result);
        return result with { Turns = run.Turns };
    }

    /// <summary>Trace of the question forms: kinds, merged / left-out questions, dropped suggestions.</summary>
    private async Task QuestionEventAsync(Section s, DraftResult r)
    {
        var parts = new List<string> { $"{r.Questions.Count} question{(r.Questions.Count == 1 ? "" : "s")} ({QuestionForms.Describe(r.Questions)})" };
        if (r.Questions.Count > 0) parts.Add("points " + string.Join(" / ", r.Questions.Select(q => q.Points)));
        if (r.MergedQuestions > 0) parts.Add($"{r.MergedQuestions} duplicate{(r.MergedQuestions == 1 ? "" : "s")} merged");
        if (r.LeftOutQuestions.Count > 0)
            parts.Add($"{r.LeftOutQuestions.Count} left for later (max {QuestionForms.MaxOpenPerDraft} per draft): " +
                      string.Join("; ", r.LeftOutQuestions.Select(q => $"\"{EventWriter.Trim(q.Text, 60)}\" ({q.Points})")));
        await events.WriteAsync(s.ProjectId, s.Id, "info", $"{s.Title} · questions: {string.Join(" · ", parts)}");
        if (r.DroppedSuggestions.Count > 0)
            await events.WriteAsync(s.ProjectId, s.Id, "info", $"{s.Title} · question suggestion dropped, no source for its figure: {EventWriter.Trim(string.Join("; ", r.DroppedSuggestions), 600)}");
        if (r.QuestionNotes.Count > 0)
            await events.WriteAsync(s.ProjectId, s.Id, "info", $"{s.Title} · question form: {EventWriter.Trim(string.Join("; ", r.QuestionNotes), 600)}");
    }

    /// <summary>Texts whose figures count as sourced for this section.</summary>
    private static List<string> FactCorpus(DraftInput input, List<string> expertTexts)
    {
        var texts = FigureSources.Base(input.Ctx);   // never the winning-section examples
        texts.AddRange(expertTexts);
        texts.AddRange(input.Dependencies.Select(d => d.Content));
        if (input.IncludeExpertInput) texts.Add(input.Section.Content);   // what the expert already wrote
        return texts;
    }

    private static List<DateOnly> KnownDates(KnowledgeContext ctx) => FigureSources.KnownDates(ctx);

    public static List<string> BoostTags(SectionConfig cfg, Playbook? pb)
        => cfg.KnowledgeTags.Concat(pb?.Inputs.Kb ?? []).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Playbook block for prompts: version, decision items and the markdown body verbatim.</summary>
    public static string PlaybookBlock(Playbook pb)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Section playbook (\"{pb.Key}\" v{pb.Version}{(string.IsNullOrWhiteSpace(pb.LearnedFrom) ? "" : ", learned from: " + pb.LearnedFrom)}):");
        if (pb.DecisionItems.Count > 0)
            sb.AppendLine($"Decision items (RFP quotes alone never make them sourced): {string.Join(", ", pb.DecisionItems)}");
        sb.AppendLine("<<<playbook");
        sb.AppendLine(pb.Body);
        sb.AppendLine("playbook>>>");
        return sb.ToString();
    }

    /// <summary>RFP passages for the playbook's RFP signals, deduplicated, capped.</summary>
    private static string PrefetchRfp(KnowledgeContext ctx, IEnumerable<string> terms, int maxChars = 6000)
    {
        var seen = new HashSet<string>();
        var sb = new StringBuilder();
        foreach (var term in terms)
            foreach (var h in KnowledgeSearch.SearchFiles(ctx.RfpFiles, term, "rfp", 2))
            {
                if (!seen.Add(h.Text) || sb.Length + h.Text.Length > maxChars) continue;
                sb.AppendLine($"(signal: {term})\n{h.Text}\n");
            }
        return sb.ToString();
    }

    /// <summary>
    /// Approved, unexpired facts (kb_document type "fact") whose tags meet the section's knowledge tags (sections without
    /// tags, such as the understanding of the client's needs, get none). Facts are short, so they go into the task
    /// directly instead of waiting for a search.
    /// </summary>
    public static List<KbDocument> CompanyFacts(KnowledgeContext ctx, IReadOnlyCollection<string> tags, int max = 30)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return ctx.Documents
            .Where(d => d.Type == KbDocument.Fact && d.Approved && (d.ValidUntil is null || d.ValidUntil >= today)
                        && d.Tags.Any(t => tags.Contains(t, StringComparer.OrdinalIgnoreCase)))
            .OrderBy(d => KbAreas.Find(d.Area)?.Priority ?? 9).ThenBy(d => d.Area).ThenBy(d => d.Topic).ThenByDescending(d => d.AsOf)
            .Take(max).ToList();
    }

    /// <summary>Past projects comparable to this RFP: same industry and shared technologies.</summary>
    private static List<KbProject> ComparableProjects(KnowledgeContext ctx, int max = 3)
    {
        var rfp = KnowledgeSearch.NormWs(KnowledgeSearch.Fold(string.Join("\n", ctx.RfpFiles.Select(f => f.Text))));
        return ctx.KbProjects
            .Select(p => new { p, score = (ExpertMatcher.IndustryInRfp(p.Industry, rfp) ? 3 : 0) + p.Technologies.Count(t => ExpertMatcher.TechInRfp(t, rfp)) })
            .Where(x => x.score > 0).OrderByDescending(x => x.score).ThenByDescending(x => x.p.Year)
            .Take(max).Select(x => x.p).ToList();
    }

    private static DraftResult Normalize(JsonElement args, SectionConfig cfg, GroundingCheck check, QuestionForms.Reader forms, RfpBrief? brief, double criteriaWeight)
    {
        var byKey = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        if (args.TryGetProperty("items", out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var it in arr.EnumerateArray())
            {
                var key = AgentLoop.Str(it, "key");
                if (cfg.Checklist.All(c => !c.Key.Equals(key, StringComparison.OrdinalIgnoreCase))) { check.Errors.Add($"unknown checklist key '{key}'"); continue; }
                if (!byKey.TryAdd(key, it)) check.Errors.Add($"checklist key '{key}' appears more than once");
            }
        else check.Errors.Add("items must be an array");

        var items = new List<SectionItem>();
        foreach (var c in cfg.Checklist)
        {
            var item = new SectionItem { Key = c.Key, Text = c.Text, Weight = c.Weight };
            if (byKey.TryGetValue(c.Key, out var el))
                (item.State, item.Note, item.Sources) = check.CheckItem(el, c.Key);
            else
            {
                check.Errors.Add($"checklist key '{c.Key}' is missing in items");
                item.State = ItemState.Missing;
                item.Note = "not assessed";
            }
            items.Add(item);
        }

        var questions = new List<SectionQuestion>();
        if (args.TryGetProperty("questions", out var qs) && qs.ValueKind == JsonValueKind.Array)
            foreach (var q in qs.EnumerateArray())
            {
                var text = q.ValueKind == JsonValueKind.String ? q.GetString() ?? "" : AgentLoop.Str(q, "text");
                if (string.IsNullOrWhiteSpace(text)) continue;
                var ik = AgentLoop.Str(q, "itemKey");
                var match = cfg.Checklist.FirstOrDefault(c => c.Key.Equals(ik, StringComparison.OrdinalIgnoreCase))?.Key;
                var question = new SectionQuestion { Text = text.Trim(), ItemKey = match };
                if (q.ValueKind == JsonValueKind.Object) forms.Apply(q, question);
                questions.Add(question);
            }
        foreach (var m in items.Where(i => i.State == ItemState.Missing && questions.All(q => q.ItemKey != i.Key)))
        {
            check.Errors.Add($"item '{m.Key}' is missing but has no question for the expert");
            questions.Add(new SectionQuestion { Text = $"Please provide: {m.Text}", ItemKey = m.Key });
        }

        // Points by the engine (item weight, criteria, MUST requirements); duplicates merged; at most 5, most important first.
        foreach (var q in questions) q.Points = QuestionForms.Points(q, items, brief, criteriaWeight);
        var (kept, merged, leftOut) = QuestionForms.Limit(questions, items);

        var content = System.Text.RegularExpressions.Regex.Replace(AgentLoop.Str(args, "content"), @"<!--[\s\S]*?-->", "").Trim();
        if (string.IsNullOrWhiteSpace(content)) check.Errors.Add("content is empty; write at least a skeleton with [TBD] placeholders");
        return new DraftResult(content, items, kept, 0, [])
        {
            QuestionNotes = forms.Notes, DroppedSuggestions = forms.Dropped, MergedQuestions = merged.Count, LeftOutQuestions = leftOut,
        };
    }

    /// <summary>Target language for the proposal: the project's explicit choice when set, else detected from the RFP.</summary>
    public static string ResolveLanguage(KnowledgeContext ctx)
        => ProposalLanguage.Normalize(ctx.Project.Language) ?? DetectLanguage(string.Join("\n", ctx.RfpFiles.Select(f => f.Text)));

    /// <summary>Crude but deterministic: Czech / Slovak / German / Polish diacritics, otherwise English.</summary>
    public static string DetectLanguage(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "English";
        var sample = text.Length > 20000 ? text[..20000] : text;
        var letters = sample.Count(char.IsLetter);
        if (letters == 0) return "English";
        double Ratio(string chars) => (double)sample.Count(c => chars.Contains(char.ToLowerInvariant(c))) / letters;
        if (Ratio("ěščřžůťďň") > 0.004) return "Czech";
        // Slovak by its own letters only: "ä" and the letters shared with Czech made German tenders "Slovak" (found by the eval loop)
        if (Ratio("ľĺŕô") > 0.002) return "Slovak";
        if (Ratio("ąęłńśźż") > 0.004) return "Polish";
        if (Ratio("äöüß") > 0.004) return "German";
        return "English";
    }

    private static string BuildTask(DraftInput input, List<ProjectFile> sectionMaterials, List<KbDocument> examples, string language)
    {
        var s = input.Section;
        var cfg = input.Config;
        var p = input.Ctx.Project;
        var sb = new StringBuilder();
        sb.AppendLine($"Project: {p.Name} for customer {p.Customer}" + (p.Deadline is { } d ? $", submission deadline {d:yyyy-MM-dd}." : "."));
        sb.AppendLine($"Today: {DateTime.UtcNow:yyyy-MM-dd}");
        sb.AppendLine();
        sb.AppendLine($"Section {s.Number} \"{s.Title}\" (type \"{cfg.Title}\", key {cfg.Key}, fill mode {cfg.FillMode}).");
        sb.AppendLine($"What this type of section contains: {cfg.Content}");
        if (!string.IsNullOrWhiteSpace(s.RfpRef)) sb.AppendLine($"It answers this point of the RFP: {s.RfpRef}");
        if (!string.IsNullOrWhiteSpace(s.OutlineReason)) sb.AppendLine($"Why the proposal has this part: {s.OutlineReason}");
        if (!string.IsNullOrWhiteSpace(s.Instructions))
            sb.AppendLine($"INSTRUCTIONS for this part (from the bid manager / outline; follow them, they override the playbook's structure and length): {s.Instructions}");
        if (Budget.DrafterLine(s) is { } budgetLine) sb.AppendLine(budgetLine);
        if (s.OutputForm == OutputForm.Slides)
            sb.AppendLine("""
FORM: SLIDES. This part is presented (workshop / presentation), not read. Write the content as a slide deck in markdown:
- every slide starts with "### <slide title>" (a statement, max ~8 words), nothing before the first slide;
- per slide at most 5 bullets ("- "), each at most ~15 words, or one small table (max 5 rows x 4 columns), or 2 short sentences;
- optionally one line "> Notes: <what the presenter says>" at the end of a slide;
- size the deck to the time slot in the instructions (about 1 slide per 2-3 minutes); without a slot 3-6 slides.
Checklist items, sources, placeholders and questions work as usual; keep [TBD: ...] placeholders on the slides.
""");
        if (input.OutlineParts.Count > 0)
        {
            sb.AppendLine("Outline of this proposal (other parts; do not cover what another part covers, refer to it instead):");
            foreach (var (num, title, type, instr) in input.OutlineParts)
                sb.AppendLine($"- {num} {title} [{type}]{(string.IsNullOrWhiteSpace(instr) ? "" : " — " + EventWriter.Trim(instr, 160))}");
        }
        if (input.MissingDependencies.Count > 0)
            sb.AppendLine($"Not part of this proposal (normally an input of this section): {string.Join(", ", input.MissingDependencies)}. " +
                          "Take what you need from the sources directly, or leave it as [TBD]; never refer the reader to a part that does not exist.");
        if (!string.IsNullOrWhiteSpace(cfg.SourceInProcess)) sb.AppendLine($"Usual source in our process: {cfg.SourceInProcess}");
        if (cfg.KnowledgeTags.Count > 0) sb.AppendLine($"Relevant knowledge-base tags: {string.Join(", ", cfg.KnowledgeTags)}");
        sb.AppendLine(cfg.FillMode switch
        {
            FillMode.Contributed => "Fill mode contributed: the expert is the author. Draft a solid skeleton from what the sources support and ask pointed questions for the rest.",
            FillMode.Computed => "Fill mode computed: built from data (people, rate cards). Do not invent any number or person; leave items missing with a question when the data is not there.",
            _ => "Fill mode generated: you write the full text, the owner approves it.",
        });
        sb.AppendLine();
        sb.AppendLine("Checklist (rate every key exactly once):");
        foreach (var c in cfg.Checklist) sb.AppendLine($"- \"{c.Key}\" (weight {c.Weight}): {c.Text}");
        if (cfg.Checklist.Any(c => c.Key.StartsWith(Outline.RfpItemPrefix) || c.Key.StartsWith(Outline.UserItemPrefix)))
            sb.AppendLine($"Items \"{Outline.RfpItemPrefix}*\" / \"{Outline.UserItemPrefix}*\" are what THIS client explicitly asks for in this part (from the RFP or the bid manager). " +
                          "Answer each one visibly in the content, in the client's words. Sourced when a source gives exactly what is asked; missing → a question naming the client's request.");
        sb.AppendLine();
        sb.AppendLine(input.Owner is null
            ? "Section owner: none found."
            : $"Section owner: {input.Owner.Name} (expert:{input.Owner.Id}), {input.Owner.RoleTitle}, location {input.Owner.Location}, languages {string.Join(", ", input.Owner.Languages)}, email {input.Owner.Email}.");
        if (input.Backups.Count > 0) sb.AppendLine("Backups: " + string.Join(", ", input.Backups.Select(b => $"{b.Name} (expert:{b.Id}, {b.RoleTitle}, {b.Location})")));

        if (cfg.FillMode == FillMode.Computed || cfg.Key is "team" or "cover-letter")
        {
            sb.AppendLine();
            sb.AppendLine("Experts matched to the proposal sections by the engine (deterministic, may be used as named people with their verified location, languages and email):");
            foreach (var (sec, o) in input.AllOwners)
                sb.AppendLine(o is null ? $"- {sec}: no expert" : $"- {sec}: {o.Name} (expert:{o.Id}), {o.RoleTitle}, location {o.Location}, languages {string.Join(", ", o.Languages)}, email {o.Email}, allocation {o.AllocationPct} %{(o.AvailableFrom is { } af ? $", available from {af:yyyy-MM-dd}" : "")}");
        }

        if (input.Dependencies.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Sections this one builds on (already drafted; keep consistent, do not contradict):");
            foreach (var (key, title, content) in input.Dependencies)
                sb.AppendLine($"### {title} ({key})\n{(content.Length == 0 ? "(empty)" : EventWriter.Trim(content, 2500))}\n");
        }

        if (input.IncludeExpertInput)
        {
            var answered = s.Questions.Where(q => q.Status == "answered").ToList();
            if (answered.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Answers from our expert (cite as kind \"expert\", ref \"expert:<name>\", quote the answer verbatim):");
                foreach (var q in answered)
                    sb.AppendLine($"- Q: {q.Text}{(q.Kind == QuestionKind.Text ? "" : $" [{QuestionForms.FormLine(q)}]")}\n  A: {q.Answer}" +
                                  (QuestionForms.Statement(q) != q.Answer ? $" (confirms: {QuestionForms.Statement(q)})" : ""));
            }
            var approved = s.Items.Where(i => i.State == ItemState.Approved).ToList();
            if (approved.Count > 0) sb.AppendLine("Items approved by the expert (keep their meaning): " + string.Join(", ", approved.Select(i => i.Key)));
            if (s.Content.Length > 0) sb.AppendLine($"\nCurrent content of this section (improve it, keep what the expert wrote):\n{EventWriter.Trim(s.Content, 5000)}");
        }

        if (sectionMaterials.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Materials uploaded for this section (use read_materials; cite as kind \"material\" with a verbatim quote):");
            foreach (var m in sectionMaterials) sb.AppendLine($"- material:{m.Id} {m.FileName} ({m.Text.Length} chars){(m.Text.Length <= 3000 ? "\n" + m.Text : "")}");
        }

        if (input.Playbook is { } pb)
        {
            sb.AppendLine();
            sb.AppendLine(PlaybookBlock(pb));
            if (pb.Inputs.Rfp.Count > 0 && input.Ctx.RfpFiles.Count > 0)
            {
                var pre = PrefetchRfp(input.Ctx, pb.Inputs.Rfp);
                if (pre.Length > 0) sb.AppendLine($"RFP passages for the playbook's signals (verbatim, quotable):\n{pre}");
            }
            if (pb.Inputs.PastProjects)
            {
                var comparable = ComparableProjects(input.Ctx);
                if (comparable.Count > 0)
                {
                    sb.AppendLine("Comparable past projects (same industry / technologies as this RFP):");
                    foreach (var kp in comparable)
                        sb.AppendLine($"- [kb_project:{kp.Id}] {kp.Name} · {kp.Customer} · {kp.Industry} · {kp.Year} · reference {(kp.ReferenceApproved ? "APPROVED for quoting" : "NOT approved for quoting")}\n  Technologies: {string.Join(", ", kp.Technologies)}\n  {EventWriter.Trim(kp.Summary, 400)}\n  Outcome: {EventWriter.Trim(kp.Outcome, 250)}");
                    sb.AppendLine();
                }
            }
        }

        var companyFacts = CompanyFacts(input.Ctx, BoostTags(cfg, input.Playbook));
        if (companyFacts.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Approved company facts from the knowledge base (checked against their source document when they were added). " +
                          "Use them where they answer a checklist item instead of [TBD]; cite as kind \"kb_document\" with its ref and quote the fact. " +
                          "Mind \"applies to\" (which company or unit) and \"as of\" (the date); do not present a group figure as one subsidiary's:");
            foreach (var f in companyFacts)
                sb.AppendLine($"- [kb_document:{f.Id}] {f.Title}: {EventWriter.Trim(f.Content, 400)}" +
                              (f.Scope is { Length: > 0 } || f.AsOf is not null
                                  ? $" ({string.Join("; ", new[] { f.Scope is { Length: > 0 } sc ? "applies to " + sc : null, f.AsOf is { } ao ? $"as of {ao:yyyy-MM-dd}" : null }.OfType<string>())})"
                                  : ""));
        }

        if (examples.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine(WinningSections.Block(examples, language));
        }

        if (RfpBrief.FromJson(p.RfpBrief) is { } brief)
        {
            sb.AppendLine();
            sb.AppendLine("RFP brief (structured reading of the whole RFP, shared by all sections; quote the RFP itself, not the brief):");
            sb.AppendLine(brief.Format());
            if (brief.Requirements.Count > 0 && input.OwnsComplianceMatrix)
                sb.AppendLine($"COMPLIANCE MATRIX: this part holds the proposal's compliance matrix. It needs one row for EVERY requirement of the brief " +
                              $"({brief.Requirements.Count}, of which {brief.Requirements.Count(r => r.Priority == "MUST")} MUST; issues and risks get no row): the client's ID " +
                              "in an ID column, the compliance level (Full / Partial / Alternative / Not offered, or the client's own levels) in a compliance column. " +
                              "The engine checks the rows. Every MUST row marked Full needs complianceEvidence {id, sources}: a kb_document / kb_project / material " +
                              "source or an expert answer quoted verbatim (an RFP quote only restates the requirement); without it keep Full, add **[TBD: confirm]** and ask (do not retreat to Partial for lack of evidence).");
            else if (brief.Requirements.Count > 0 && cfg.Key is "solution" or "requirements-response")
                sb.AppendLine("The full compliance matrix is in another part of this proposal. If this part has a compliance table anyway, every MUST row " +
                              "marked Full needs complianceEvidence {id, sources} (KB, material or a verbatim expert answer).");
        }

        sb.AppendLine();
        var rfpLang = DetectLanguage(string.Join("\n", input.Ctx.RfpFiles.Select(f => f.Text)));
        if (string.Equals(language, rfpLang, StringComparison.OrdinalIgnoreCase))
            sb.AppendLine($"LANGUAGE: write the proposal content, notes and questions in {language}.");
        else
            sb.AppendLine($"LANGUAGE: the RFP is written in {rfpLang}, but this proposal MUST be written in {language}. Write the section content, checklist notes and questions in {language}. Keep requirement IDs exact and copy verbatim RFP quotes in their original language inside sources[].quote.");
        if (input.Ctx.RfpFiles.Count == 0) sb.AppendLine("No RFP file was uploaded. Everything that depends on the RFP is missing.");
        var budget = 40000;
        foreach (var f in input.Ctx.RfpFiles)
        {
            var text = f.Text.Length <= budget ? f.Text : f.Text[..budget] + "\n[... truncated, use read_rfp to search the rest ...]";
            budget = Math.Max(0, budget - text.Length);
            sb.AppendLine($"RFP file \"{f.FileName}\" ({f.PageCount} pages, {f.Text.Length} chars):\n<<<\n{text}\n>>>");
            if (budget == 0) break;
        }
        return sb.ToString();
    }
}

/// <summary>Tools shared by the drafter and the assistant profiles.</summary>
public static class SharedTools
{
    public static AgentTool SearchKnowledge(KnowledgeContext ctx, IReadOnlyCollection<string> boostTags) => new(
        "search_knowledge",
        "Keyword search in the company knowledge base (documents: references, terms, certificates, methods, company profile, rate cards, templates; past projects; experts) and in this project's files. Returns snippets with refs like kb_document:7, kb_project:3, expert:4, material:12.",
        """{"type":"object","properties":{"query":{"type":"string","description":"a few keywords"}},"required":["query"]}""",
        a =>
        {
            var hits = KnowledgeSearch.Search(ctx, AgentLoop.Str(a, "query"), boostTags);
            return Task.FromResult(new ToolOutcome(KnowledgeSearch.Format(hits), $"{hits.Count} hits"));
        });

    public static AgentTool ReadRfp(KnowledgeContext ctx) => new(
        "read_rfp",
        "Return RFP passages matching the query, verbatim with page markers. Quotes for rfp sources must be copied from here.",
        """{"type":"object","properties":{"query":{"type":"string"}},"required":["query"]}""",
        a =>
        {
            if (ctx.RfpFiles.Count == 0) return Task.FromResult(new ToolOutcome("No RFP uploaded.", "no RFP"));
            var hits = KnowledgeSearch.SearchFiles(ctx.RfpFiles, AgentLoop.Str(a, "query"), "rfp");
            return Task.FromResult(new ToolOutcome(KnowledgeSearch.Format(hits), $"{hits.Count} passages"));
        });

    public static AgentTool ReadMaterials(IReadOnlyList<ProjectFile> materials) => new(
        "read_materials",
        "Return passages of the materials uploaded for this section that match the query (verbatim). Empty query returns the beginning.",
        """{"type":"object","properties":{"query":{"type":"string"}},"required":["query"]}""",
        a =>
        {
            if (materials.Count == 0) return Task.FromResult(new ToolOutcome("No materials uploaded for this section.", "none"));
            var hits = KnowledgeSearch.SearchFiles(materials, AgentLoop.Str(a, "query"), "material");
            return Task.FromResult(new ToolOutcome(KnowledgeSearch.Format(hits), $"{hits.Count} passages"));
        });
}
