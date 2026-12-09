using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NoClue.Api.Data;

namespace NoClue.Api.Agents;

public sealed record ChatRequest(string? Author, string? Message);
public sealed record ChatResult(List<ChatMessage> Messages, SectionPatch? Patch);

/// <summary>Assistant profile for the section workspace. It may only propose patches; it never applies them.</summary>
public sealed class SectionAssistant(NoClueDb db, AgentLoop loop, EventWriter events, IWebHostEnvironment env)
{
    public const string SystemPrompt = """
You are the Proposal Manager section assistant. You work with our internal expert on ONE section of a proposal answering a customer RFP.
You help them complete the section: answer their questions, look things up, and turn what they tell you into a proposed change.

Rules
- You cannot change the section yourself. To suggest a change call propose_patch; the expert accepts or rejects it.
  Never say the section was updated — say you proposed a change for them to accept. Saying you proposed a change
  without having called propose_patch in this reply is an error: nothing exists until the tool returns a patch id.
- Propose a patch when the expert gives you facts, asks you to update/rewrite/add something, or when a material they uploaded
  answers a checklist item. One patch per reply. newContent is the FULL new markdown body of the section (keep everything that
  stays valid; replace **[TBD]** placeholders the new facts resolve). itemUpdates only for items whose state really changes.
- Item states you may propose: missing, drafted, sourced. Sourced needs a source:
  - what the expert stated in this chat: kind "expert", ref "expert:<author name>", quote = their words verbatim (a contiguous part of their message);
  - RFP / materials: kind "rfp" / "material" with a verbatim quote from read_rfp / read_materials output;
  - knowledge base: kind "kb_document" / "kb_project" with the ref as shown by search_knowledge.
- Never invent facts, numbers, prices, names or references. If something is unknown, ask the expert.
- Figures in newContent: every number, amount, percentage, date and requirement ID must come from the RFP, the knowledge
  base, materials, the expert's answers, the sections this one builds on, the current content or what the expert tells you
  in this chat. The engine checks this deterministically; a figure that only the chat gives is flagged on the patch for the
  reviewer. A figure you calculated goes into derivedFigures with the arithmetic over source numbers. Anything else is
  **[TBD: what is needed]**, never a guess.
- When the context contains an RFP brief, use its requirement IDs exactly and keep to its submission rules and constraints.
- Never state a readiness percentage (the app computes it).
- When a section playbook is given, follow its "Working with the expert" and rating guidance. Decision items need a
  kb_document / kb_project, material or expert source to be sourced; an RFP quote alone keeps them drafted.
- Reply briefly (a few sentences), in the language the expert writes in. The section content stays in the language of the RFP.
""";

    private const string PatchSchema = """
{"type":"object","properties":{
 "summary":{"type":"string","description":"One sentence: what the change does."},
 "newContent":{"type":"string","description":"Full new markdown body of the section, or omit if only item states change."},
 "itemUpdates":{"type":"array","items":{"type":"object","properties":{
   "key":{"type":"string"},
   "state":{"type":"string","enum":["missing","drafted","sourced"]},
   "note":{"type":"string"},
   "sources":{"type":"array","items":{"type":"object","properties":{
     "kind":{"type":"string","enum":["rfp","material","kb_document","kb_project","expert"]},
     "ref":{"type":"string"},"quote":{"type":"string"}},"required":["kind","ref"]}}},
   "required":["key","state"]}},
 "derivedFigures":{"type":"array","description":"Figures in newContent you calculated from source numbers.","items":{"type":"object","properties":{
   "value":{"type":"string","description":"the figure as it appears in the content, e.g. 1350000"},
   "expression":{"type":"string","description":"arithmetic over plain source numbers, e.g. 450000 + 520000 + 380000 or 12500 * 24"}},"required":["value","expression"]}}},
 "required":["summary","itemUpdates"]}
""";

    public async Task<IResult> ChatAsync(int sectionId, ChatRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Message)) return Results.BadRequest(new { error = "message is required" });
        var author = string.IsNullOrWhiteSpace(req.Author) ? "Expert" : req.Author.Trim();
        var section = await db.Sections.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sectionId, ct);
        if (section is null) return Results.NotFound();
        var config = await db.SectionConfigs.AsNoTracking().FirstOrDefaultAsync(c => c.Key == section.ConfigKey, ct);
        var ctx = await KnowledgeContext.LoadAsync(db, section.ProjectId, ct);
        var owner = ctx.Experts.FirstOrDefault(e => e.Id == section.OwnerExpertId);
        var playbook = Playbooks.Get(env.ContentRootPath, section.ConfigKey);
        var history = await db.ChatMessages.AsNoTracking().Where(m => m.SectionId == sectionId)
            .OrderByDescending(m => m.Id).Take(10).ToListAsync(ct);
        history.Reverse();

        var userMsg = new ChatMessage { SectionId = sectionId, Role = "user", Author = author, Content = req.Message.Trim() };
        db.ChatMessages.Add(userMsg);
        await db.SaveChangesAsync(ct);

        // Statements the expert made in this chat may be cited as kind "expert".
        var expertTexts = history.Where(m => m.Role == "user").Select(m => m.Content).Append(userMsg.Content)
            .Concat(section.Questions.Where(q => q.Answer is not null).Select(q => q.Answer!)).ToList();
        var sectionMaterials = ctx.Materials.Where(m => m.SectionId == sectionId).ToList();

        // Figure check of the proposed content (DR-08): document sources, usable answers, sections it builds on, current
        // content. What the expert typed in this chat is accepted but flagged on the patch (no document backs it).
        var figureCorpus = FigureSources.Base(ctx);
        figureCorpus.AddRange(await FigureSources.DependencyContentsAsync(db, section, config, playbook, ct));
        figureCorpus.Add(section.Content);
        figureCorpus.AddRange(section.Questions
            .Where(q => q.Answer is not null && q.AgentVerdict is not (AnswerVerdict.Insufficient or AnswerVerdict.Conflict) && !AnswerReviewer.IsNonAnswer(q.Answer))
            .Select(q => q.Answer!));
        var chatStatements = history.Where(m => m.Role == "user").Select(m => m.Content).Append(userMsg.Content).ToList();
        var figureDates = FigureSources.KnownDates(ctx);
        var rfpLanguage = SectionDrafter.DetectLanguage(string.Join("\n", ctx.RfpFiles.Select(f => f.Text)));

        SectionPatch? patch = null;
        var patchAttempts = 0;
        var tools = new List<AgentTool>
        {
            SharedTools.SearchKnowledge(ctx, config is null ? playbook?.Inputs.Kb ?? [] : SectionDrafter.BoostTags(config, playbook)),
            SharedTools.ReadRfp(ctx),
            SharedTools.ReadMaterials(sectionMaterials),
            new("propose_patch",
                "Propose a change of this section (new content and/or item state updates). The expert accepts or rejects it; it is not applied.",
                PatchSchema,
                async a =>
                {
                    if (patch is not null) return new ToolOutcome("A patch was already proposed in this reply. Do not propose another one.", "duplicate");
                    patchAttempts++;
                    var check = new GroundingCheck(ctx, expertTexts, sectionId, playbook?.DecisionItems);
                    var updates = new List<ItemUpdate>();
                    if (a.TryGetProperty("itemUpdates", out var arr) && arr.ValueKind == JsonValueKind.Array)
                        foreach (var u in arr.EnumerateArray())
                        {
                            var key = AgentLoop.Str(u, "key");
                            var item = section.Items.FirstOrDefault(i => i.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
                            if (item is null) { check.Errors.Add($"unknown item key '{key}' (keys: {string.Join(", ", section.Items.Select(i => i.Key))})"); continue; }
                            if (updates.Any(x => x.Key == item.Key)) { check.Errors.Add($"item '{key}' listed twice"); continue; }
                            var (state, note, sources) = check.CheckItem(u, item.Key);
                            updates.Add(new ItemUpdate { Key = item.Key, State = state, Note = note, Sources = sources });
                        }
                    var newContent = AgentLoop.Str(a, "newContent");
                    var summary = AgentLoop.Str(a, "summary");
                    if (updates.Count == 0 && string.IsNullOrWhiteSpace(newContent)) check.Errors.Add("the patch changes nothing: give newContent and/or itemUpdates");
                    var fig = PatchFigures.Check(newContent, a, figureCorpus, chatStatements, figureDates, rfpLanguage, final: patchAttempts > 1);
                    check.Errors.AddRange(fig.Errors);
                    if (fig.Unsourced.Count > 0)
                        await events.WriteAsync(section.ProjectId, sectionId, "info", $"{section.Title} · figure check: {FactCheck.Describe(fig.Unsourced)} without a source" +
                            (patchAttempts == 1 ? " — sent back for correction" : " — marked [TBD] in the proposed change"));
                    if (check.Errors.Count > 0 && patchAttempts == 1)
                        return new ToolOutcome("Validation errors, fix them and call propose_patch again:\n" + string.Join("\n", check.Errors.Select(e => "- " + e)), $"{check.Errors.Count} issues");
                    if (updates.Count == 0 && string.IsNullOrWhiteSpace(newContent))
                        return new ToolOutcome("Patch rejected: it changes nothing.", "rejected");

                    newContent = fig.Content ?? newContent;
                    var figNote = fig.Note(author);
                    summary = string.IsNullOrWhiteSpace(summary) ? "Proposed change" : summary.Trim();
                    patch = new SectionPatch
                    {
                        SectionId = sectionId, BaseVersion = section.Version,
                        Summary = figNote is null ? summary : $"{summary} ({figNote})",
                        NewContent = string.IsNullOrWhiteSpace(newContent) ? null : newContent.Trim(),
                        ItemUpdates = updates,
                    };
                    db.SectionPatches.Add(patch);
                    await db.SaveChangesAsync(ct);
                    if (fig.ChatOnly.Count > 0)
                        await events.WriteAsync(section.ProjectId, sectionId, "info", $"{section.Title} · figure check: {FactCheck.Describe(fig.ChatOnly)} only from {author}'s chat message, no document backs it — flagged on patch #{patch.Id}");
                    var downgraded = check.Errors.Count > 0 ? $" Some claims were downgraded: {string.Join("; ", check.Errors)}." : "";
                    var flagged = fig.ChatOnly.Count > 0 ? $" The patch is flagged: {FactCheck.Describe(fig.ChatOnly)} comes only from the chat; tell the expert no document backs it." : "";
                    return new ToolOutcome($"Patch #{patch.Id} stored as proposed. The expert must accept it; it is NOT applied.{downgraded}{flagged} Now reply to the expert.",
                        $"patch #{patch.Id} proposed ({updates.Count} item updates{(patch.NewContent is null ? "" : ", new content")})");
                }),
        };

        var profile = new AgentProfile { Name = "assistant", SystemPrompt = SystemPrompt, Tools = tools, MaxTurns = 8 };
        var messages = new List<LlmMessage> { new("system", SystemPrompt), new("user", BuildContext(section, config, owner, sectionMaterials, ctx, playbook)) };
        foreach (var m in history) messages.Add(new LlmMessage(m.Role == "assistant" ? "assistant" : "user", m.Role == "assistant" ? m.Content : $"{m.Author}: {m.Content}"));
        var replyLang = SectionDrafter.DetectLanguage(userMsg.Content);
        messages.Add(new LlmMessage("user", $"{author}: {userMsg.Content}\n\n(Reply in {replyLang}. If you change anything, call propose_patch first.)"));

        string reply;
        try
        {
            var label = $"{section.Title} · assistant";
            var run = await loop.RunAsync(profile, messages, section.ProjectId, sectionId, label, ct);
            reply = run.FinalText?.Trim() ?? "";
            if (patch is null && reply.Length > 0)
            {
                // Guard: the model sometimes claims a proposal without calling the tool. One check round.
                messages.Add(new LlmMessage("assistant", reply));
                messages.Add(new LlmMessage("user", "System check: you did not call propose_patch in this reply, so nothing was proposed. "
                    + "If your reply says or implies that you proposed or made a change, call propose_patch now and then reply again. "
                    + $"Otherwise answer exactly NO_PATCH."));
                var check = await loop.RunAsync(profile, messages, section.ProjectId, sectionId, label, ct);
                var text = check.FinalText?.Trim() ?? "";
                if (patch is not null && text.Length > 0 && !text.Contains("NO_PATCH", StringComparison.Ordinal)) reply = text;
                else if (patch is null && !text.Contains("NO_PATCH", StringComparison.Ordinal) && text.Length > 0) reply = text;
            }
            if (reply.Length == 0)
                reply = patch is not null ? $"I proposed a change: {patch.Summary}. Please review and accept or reject it."
                    : "Sorry, I could not finish the answer. Please try again.";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            reply = $"Sorry, the assistant failed: {EventWriter.Trim(ex.Message, 200)}";
            await events.WriteAsync(section.ProjectId, sectionId, "error", $"{section.Title} · assistant failed: {EventWriter.Trim(ex.Message, 300)}");
        }

        var botMsg = new ChatMessage { SectionId = sectionId, Role = "assistant", Author = "Proposal Manager", Content = reply, PatchId = patch?.Id };
        db.ChatMessages.Add(botMsg);
        await db.SaveChangesAsync(ct);
        if (patch is not null)
            await events.WriteAsync(section.ProjectId, sectionId, "result", $"{section.Title} · assistant proposed a patch for {author}: {EventWriter.Trim(patch.Summary, 200)}");

        return Results.Ok(new ChatResult([userMsg, botMsg], patch));
    }

    private static string BuildContext(Section s, SectionConfig? cfg, Expert? owner, List<ProjectFile> materials, KnowledgeContext ctx, Playbook? playbook)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Project: {ctx.Project.Name} for {ctx.Project.Customer}" + (ctx.Project.Deadline is { } d ? $", deadline {d:yyyy-MM-dd}" : ""));
        sb.AppendLine($"Section {s.Number} \"{s.Title}\" (key {s.ConfigKey}, fill mode {s.FillMode}, status {s.Status}, version {s.Version}).");
        if (cfg is not null) sb.AppendLine($"What it must contain: {cfg.Content}");
        sb.AppendLine(owner is null ? "Owner: none" : $"Owner: {owner.Name}, {owner.RoleTitle}");
        sb.AppendLine("\nChecklist items (key · state · note · sources):");
        foreach (var i in s.Items)
            sb.AppendLine($"- {i.Key}{(playbook?.DecisionItems.Contains(i.Key) == true ? " [decision item]" : "")} (weight {i.Weight}) {i.Text} · {i.State}{(i.Note is null ? "" : " · " + i.Note)}{(i.Sources.Count == 0 ? "" : " · " + string.Join(", ", i.Sources.Select(x => x.Ref)))}");
        if (s.Questions.Count > 0)
        {
            sb.AppendLine("\nQuestions for the expert:");
            foreach (var q in s.Questions)
                sb.AppendLine($"- [{q.Status}] {q.Text}{(q.ItemKey is null ? "" : $" (item {q.ItemKey})")}{(q.Kind == QuestionKind.Text ? "" : $" [{QuestionForms.FormLine(q)}]")}" +
                              $"{(q.Answer is null ? "" : $" → {q.Answer}")}{(QuestionForms.Statement(q) != (q.Answer ?? "") ? $" (confirms: {QuestionForms.Statement(q)})" : "")}");
        }
        sb.AppendLine(materials.Count == 0 ? "\nNo materials uploaded for this section." : "\nMaterials uploaded for this section (use read_materials): " + string.Join(", ", materials.Select(m => $"material:{m.Id} {m.FileName}")));
        sb.AppendLine($"\nCurrent content:\n<<<\n{(s.Content.Length == 0 ? "(empty)" : EventWriter.Trim(s.Content, 8000))}\n>>>");
        if (playbook is not null) sb.AppendLine("\n" + SectionDrafter.PlaybookBlock(playbook));
        if (FigureSources.BriefBlock(ctx.Project) is { } brief) sb.AppendLine("\n" + brief);
        sb.AppendLine("\nThe conversation with the expert follows.");
        return sb.ToString();
    }
}
