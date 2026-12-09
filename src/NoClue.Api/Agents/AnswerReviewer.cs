using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using NoClue.Api.Data;

namespace NoClue.Api.Agents;

/// <summary>
/// Reviews expert answers in the background. Per section: debounce, coalesce all pending answers into one run,
/// run once more afterwards if answers arrived meanwhile. Each run has its own DI scope. The agent proposes
/// (one patch with Origin = answers) and asks follow-ups; it never changes items or content by itself.
/// </summary>
public sealed class AnswerReviewer(IServiceScopeFactory scopes, EventWriter events, IWebHostEnvironment env, ILogger<AnswerReviewer> log)
{
    public static TimeSpan Debounce { get; set; } = TimeSpan.FromSeconds(5);

    private sealed class Slot { public CancellationTokenSource? Delay; public bool Running; public bool Again; }
    private readonly Dictionary<int, Slot> _slots = [];
    private readonly Lock _gate = new();

    /// <summary>Schedules a review of the section's pending answers (debounced unless <paramref name="immediate"/>).</summary>
    public void Schedule(int sectionId, bool immediate = false)
    {
        Slot slot;
        CancellationTokenSource cts;
        lock (_gate)
        {
            if (!_slots.TryGetValue(sectionId, out slot!)) _slots[sectionId] = slot = new Slot();
            if (slot.Running) { slot.Again = true; return; }   // picked up right after the current run
            slot.Delay?.Cancel();
            slot.Delay = cts = new CancellationTokenSource();
        }
        _ = Task.Run(async () =>
        {
            if (!immediate)
            {
                await AgentStatus.SetAsync(scopes, sectionId, AgentStates.Queued, "Waiting a few seconds for more answers…");
                try { await Task.Delay(Debounce, cts.Token); } catch (OperationCanceledException) { return; }
            }
            lock (_gate)
            {
                if (slot.Delay != cts) return;           // a newer schedule replaced this one
                slot.Delay = null;
                if (slot.Running) { slot.Again = true; return; }
                slot.Running = true;
                slot.Again = false;
            }
            while (true)
            {
                await RunSafeAsync(sectionId);
                lock (_gate)
                {
                    if (!slot.Again) { slot.Running = false; break; }
                    slot.Again = false;
                }
            }
        });
    }

    /// <summary>Reviews the section's pending answers now and waits for the result (eval loop; errors are thrown).</summary>
    public Task ReviewNowAsync(int sectionId) => ReviewAsync(sectionId, allowRerun: true);

    private async Task RunSafeAsync(int sectionId)
    {
        try { await ReviewAsync(sectionId, allowRerun: true); }
        catch (Exception ex)
        {
            log.LogError(ex, "Answer review of section {Id} failed", sectionId);
            await AgentStatus.SetAsync(scopes, sectionId, AgentStates.Idle, $"Review failed: {EventWriter.Trim(ex.Message, 160)}");
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<NoClueDb>();
            var s = await db.Sections.AsNoTracking().FirstOrDefaultAsync(x => x.Id == sectionId);
            if (s is not null) await events.WriteAsync(s.ProjectId, s.Id, "error", $"{s.Title} · answer review failed: {EventWriter.Trim(ex.Message, 300)}");
        }
    }

    // ---------- one review run ----------

    /// <summary>FollowUpForm carries the closed form of the follow-up (kind, options, suggestion, unit), validated.</summary>
    private sealed record Review(string QuestionId, string Verdict, string Note, string? FollowUp, SectionQuestion? FollowUpForm = null);
    private sealed record ReviewResult(List<Review> Reviews, string? NewContent, List<ItemUpdate> Updates, string Summary, List<(string Key, string Note)> CrossNotes,
        PatchFigureResult Figures, List<string> DroppedSuggestions);

    /// <summary>Figure sources of the section besides the answers (DR-08): KB, RFP, materials, sections it builds on, current content.</summary>
    private sealed record FigureContext(List<string> Corpus, List<DateOnly> Dates, string Language);

    private static readonly Regex NonAnswer = new(
        @"^\W*(i\s+)?(don'?t|do not|dont)\s+know|^\W*(no idea|not sure|unknown|n/?a|tbd|nevím|nevim|netuším|nevíme|zatím nevíme|not decided|no)\W*$|\b(don'?t|do not) know\b|\bnevím\b|\bnetuším\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>"I don't know", "no", "nevím" … — such an answer never makes an item sourced.</summary>
    public static bool IsNonAnswer(string answer)
        => answer.Trim().Length < 80 && NonAnswer.IsMatch(answer.Trim());

    private async Task ReviewAsync(int sectionId, bool allowRerun)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NoClueDb>();
        var loop = scope.ServiceProvider.GetRequiredService<AgentLoop>();
        var s = await db.Sections.AsNoTracking().FirstOrDefaultAsync(x => x.Id == sectionId);
        if (s is null) return;
        var pending = s.Questions.Where(q => q.Status == "answered" && q.AgentVerdict == AnswerVerdict.Pending && !string.IsNullOrWhiteSpace(q.Answer)).ToList();
        if (pending.Count == 0)
        {
            await AgentStatus.SetAsync(scopes, sectionId, AgentStates.Idle, "No new answers to review");
            return;
        }

        var who = string.Join(", ", pending.Select(q => q.AnsweredBy ?? "an expert").Distinct());
        var working = $"Reviewing {pending.Count} answer{(pending.Count == 1 ? "" : "s")} from {who}";
        await AgentStatus.SetAsync(scopes, sectionId, AgentStates.Working, working);
        await events.WriteAsync(s.ProjectId, s.Id, "info", $"{s.Title} · {working}");

        var config = await db.SectionConfigs.AsNoTracking().FirstOrDefaultAsync(c => c.Key == s.ConfigKey);
        var ctx = await KnowledgeContext.LoadAsync(db, s.ProjectId, CancellationToken.None);
        var playbook = Playbooks.Get(env.ContentRootPath, s.ConfigKey);
        var others = await db.Sections.AsNoTracking().Where(x => x.ProjectId == s.ProjectId && x.Id != s.Id).OrderBy(x => x.Order)
            .Select(x => new { x.ConfigKey, x.Title, x.ReadinessPct }).ToListAsync();

        // Figures in the proposed content need a source, as in the drafter (DR-08). Answers count only when judged "used".
        var corpus = FigureSources.Base(ctx);
        corpus.AddRange(await FigureSources.DependencyContentsAsync(db, s, config, playbook, CancellationToken.None));
        corpus.Add(s.Content);
        corpus.AddRange(s.Questions.Where(q => q.AgentVerdict == AnswerVerdict.Used && q.Answer is not null).Select(q => q.Answer!));
        var figures = new FigureContext(corpus, FigureSources.KnownDates(ctx), SectionDrafter.DetectLanguage(string.Join("\n", ctx.RfpFiles.Select(f => f.Text))));

        ReviewResult? result = null;
        var profile = new AgentProfile
        {
            Name = "answer-reviewer",
            SystemPrompt = SystemPrompt,
            Tools = [SharedTools.SearchKnowledge(ctx, config is null ? [] : SectionDrafter.BoostTags(config, playbook)), SharedTools.ReadRfp(ctx),
                     SharedTools.ReadMaterials(ctx.Materials.Where(m => m.SectionId == s.Id).ToList())],
            TerminalTool = "submit_review",
            TerminalDescription = "Submit the review: a verdict per answer, follow-up questions, the proposed new content and item updates. Ends the run.",
            TerminalSchema = ReviewSchema,
            MaxTurns = 8,
            OnTerminal = async (args, attempt) =>
            {
                var errors = new List<string>();
                var r = Validate(args, s, pending, ctx, playbook, others.Select(o => o.ConfigKey).ToHashSet(), figures, errors, final: attempt >= 2);
                if (r.Figures.Unsourced.Count > 0)
                    await events.WriteAsync(s.ProjectId, s.Id, "info", $"{s.Title} · figure check: {FactCheck.Describe(r.Figures.Unsourced)} without a source" +
                        (attempt == 1 ? " — sent back for correction" : " — marked [TBD] in the proposed change"));
                if (errors.Count > 0 && attempt == 1) return string.Join("\n", errors.Select(e => "- " + e));
                result = r;
                return null;
            },
        };
        var messages = new List<LlmMessage>
        {
            new("system", SystemPrompt),
            new("user", BuildTask(s, config, playbook, pending, ctx, others.Select(o => (o.ConfigKey, o.Title, o.ReadinessPct)).ToList())),
        };
        var run = await loop.RunAsync(profile, messages, s.ProjectId, s.Id, $"{s.Title} · review", CancellationToken.None);
        if (!run.Finished || result is null) throw new InvalidOperationException("The reviewer did not submit a review.");

        // Apply against the current section; if it changed meanwhile, review once more against the new version.
        var section = await db.Sections.FirstAsync(x => x.Id == sectionId);
        if (section.Version != s.Version && allowRerun)
        {
            await events.WriteAsync(s.ProjectId, s.Id, "info", $"{s.Title} · the section changed while reviewing (v{s.Version} → v{section.Version}); reviewing again");
            db.ChangeTracker.Clear();
            await ReviewAsync(sectionId, allowRerun: false);
            return;
        }
        await ApplyAsync(db, section, pending, result, ctx);
    }

    /// <summary>The answer as a statement: "yes" to a confirm question states the suggestion (W3).</summary>
    private static string Statement(SectionQuestion q) => QuestionForms.Statement(q);

    private async Task ApplyAsync(NoClueDb db, Section section, List<SectionQuestion> pending, ReviewResult r, KnowledgeContext ctx)
    {
        var used = r.Reviews.Where(x => x.Verdict == AnswerVerdict.Used).ToList();
        var content = string.IsNullOrWhiteSpace(r.NewContent) || r.NewContent.Trim() == section.Content.Trim() ? null : r.NewContent.Trim();
        SectionPatch? patch = null;
        if (content is not null || r.Updates.Count > 0)
        {
            var older = await db.SectionPatches.Where(p => p.SectionId == section.Id && p.Status == "proposed" && p.Origin == "answers").ToListAsync();
            foreach (var o in older) { o.Status = "superseded"; o.DecidedBy = "Proposal Manager"; o.DecidedAt = DateTime.UtcNow; }
            patch = new SectionPatch
            {
                SectionId = section.Id, BaseVersion = section.Version, Origin = "answers",
                QuestionIds = (used.Count > 0 ? used : r.Reviews).Select(x => x.QuestionId).ToList(),
                Summary = r.Summary, NewContent = content, ItemUpdates = r.Updates,
            };
            db.SectionPatches.Add(patch);
            await db.SaveChangesAsync();
            if (older.Count > 0)
                await events.WriteAsync(section.ProjectId, section.Id, "info", $"{section.Title} · earlier proposed change{(older.Count == 1 ? "" : "s")} {string.Join(", ", older.Select(o => "#" + o.Id))} superseded by #{patch.Id}");
        }

        var followUps = new List<SectionQuestion>();
        var answerEvents = new List<string>();
        var brief = RfpBrief.FromJson(ctx.Project.RfpBrief);
        var criteriaWeight = QuestionForms.CriteriaWeight(ctx.Project, section.Id, brief);
        foreach (var d in r.DroppedSuggestions) answerEvents.Add($"{section.Title} · follow-up suggestion dropped, no source for its figure: {d}");
        foreach (var rv in r.Reviews)
        {
            var q = section.Questions.FirstOrDefault(x => x.Id == rv.QuestionId);
            if (q is null) continue;   // deleted meanwhile
            q.AgentVerdict = rv.Verdict;
            q.AgentNote = rv.Note;
            q.PatchId = rv.Verdict == AnswerVerdict.Used ? patch?.Id : null;
            answerEvents.Add($"{section.Title} · {q.AnsweredBy ?? "Expert"}'s answer to \"{EventWriter.Trim(q.Text, 80)}\" → {rv.Verdict}: {rv.Note}");
            if (rv.FollowUp is null) continue;
            var answerer = ctx.Experts.FirstOrDefault(e => e.Name.Equals(q.AnsweredBy ?? "", StringComparison.OrdinalIgnoreCase));
            var f = new SectionQuestion
            {
                Text = rv.FollowUp, ItemKey = q.ItemKey, FollowUpOf = q.Id,
                AssigneeExpertId = answerer?.Id ?? q.AssigneeExpertId,
                AssigneeReason = answerer is not null ? $"Follow-up to {answerer.Name}'s answer" : q.AssigneeReason,
            };
            if (rv.FollowUpForm is { } form)
            {
                f.Kind = form.Kind; f.Options = form.Options; f.Suggestion = form.Suggestion; f.SuggestionSource = form.SuggestionSource; f.Unit = form.Unit;
            }
            f.Points = QuestionForms.Points(f, section.Items, brief, criteriaWeight);
            // one question per fact: a follow-up that repeats an open question is not asked again
            if (section.Questions.Where(x => x.Status == "open").Concat(followUps).Any(x => QuestionForms.Duplicate(x, f)))
            {
                answerEvents.Add($"{section.Title} · follow-up \"{EventWriter.Trim(f.Text, 80)}\" not asked: an open question already asks it");
                continue;
            }
            followUps.Add(f);
        }
        section.Questions.AddRange(followUps);
        section.UpdatedAt = DateTime.UtcNow;
        Readiness.Apply(section);   // items are unchanged; status follows the open questions
        await db.SaveChangesAsync();

        var taskNotes = new List<string>();
        foreach (var id in followUps.Select(f => f.AssigneeExpertId).OfType<int>().Distinct())
        {
            var change = await QuestionTasks.SyncAsync(db, section, id);
            if (change is not null) taskNotes.Add($"{ctx.Experts.FirstOrDefault(e => e.Id == id)?.Name ?? $"expert {id}"}: {change}");
        }
        await db.SaveChangesAsync();

        foreach (var e in answerEvents) await events.WriteAsync(section.ProjectId, section.Id, "info", e);
        foreach (var f in followUps)
            await events.WriteAsync(section.ProjectId, section.Id, "info",
                $"{section.Title} · follow-up for {ctx.Experts.FirstOrDefault(e => e.Id == f.AssigneeExpertId)?.Name ?? "the owner"}: {f.Text}");
        if (taskNotes.Count > 0) await events.WriteAsync(section.ProjectId, section.Id, "info", $"{section.Title} · tasks: {string.Join("; ", taskNotes)}");
        foreach (var (key, note) in r.CrossNotes)
        {
            var title = (await db.Sections.AsNoTracking().FirstOrDefaultAsync(x => x.ProjectId == section.ProjectId && x.ConfigKey == key))?.Title ?? key;
            await events.WriteAsync(section.ProjectId, section.Id, "info", $"Affects {title}: {note}");
        }

        var parts = new List<string>();
        if (used.Count > 0) parts.Add($"Used {used.Count} answer{(used.Count == 1 ? "" : "s")}");
        var insufficient = r.Reviews.Count(x => x.Verdict == AnswerVerdict.Insufficient);
        var conflict = r.Reviews.Count(x => x.Verdict == AnswerVerdict.Conflict);
        if (conflict > 0) parts.Add($"found {conflict} conflict{(conflict == 1 ? "" : "s")}");
        if (followUps.Count > 0) parts.Add($"asked {followUps.Count} follow-up{(followUps.Count == 1 ? "" : "s")}");
        else if (insufficient > 0) parts.Add($"{insufficient} answer{(insufficient == 1 ? "" : "s")} not usable");
        if (patch is not null) parts.Add($"change #{patch.Id} waiting for acceptance");
        var summary = parts.Count == 0 ? "Reviewed the answers, nothing to change" : string.Join(", ", parts);
        summary = char.ToUpperInvariant(summary[0]) + summary[1..];

        await events.WriteAsync(section.ProjectId, section.Id, "result",
            $"{section.Title} · {summary}" + (patch is null ? "" : $" · {EventWriter.Trim(patch.Summary, 160)}"));
        await AgentStatus.SetAsync(scopes, section.Id, AgentStates.Idle, summary);
    }

    private static ReviewResult Validate(JsonElement args, Section s, List<SectionQuestion> pending, KnowledgeContext ctx, Playbook? pb,
        HashSet<string> otherKeys, FigureContext figures, List<string> errors, bool final)
    {
        var byId = new Dictionary<string, JsonElement>();
        if (args.TryGetProperty("reviews", out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var el in arr.EnumerateArray())
            {
                var id = AgentLoop.Str(el, "questionId");
                if (pending.All(q => q.Id != id)) { errors.Add($"unknown questionId '{id}'"); continue; }
                if (!byId.TryAdd(id, el)) errors.Add($"questionId '{id}' reviewed twice");
            }
        else errors.Add("reviews must be an array");

        var reviews = new List<Review>();
        var formEls = new List<(SectionQuestion Form, JsonElement El)>();
        foreach (var q in pending)
        {
            if (!byId.TryGetValue(q.Id, out var el))
            {
                errors.Add($"answer to question '{q.Id}' was not reviewed");
                reviews.Add(new Review(q.Id, AnswerVerdict.Insufficient, "The agent could not assess this answer.", $"Could you add more detail: {q.Text}"));
                continue;
            }
            var verdict = AgentLoop.Str(el, "verdict").Trim().ToLowerInvariant();
            var note = AgentLoop.Str(el, "note").Trim();
            var follow = AgentLoop.Str(el, "followUp").Trim();
            if (verdict is not (AnswerVerdict.Used or AnswerVerdict.Insufficient or AnswerVerdict.Conflict))
            {
                errors.Add($"question '{q.Id}': verdict must be used, insufficient or conflict");
                verdict = AnswerVerdict.Insufficient;
            }
            // "uploaded: <file>" must name a material of this section (the UI uploads it first)
            if (verdict == AnswerVerdict.Used && QuestionForms.UploadedFile(q.Answer) is { } file && QuestionForms.UploadedMaterial(ctx, s.Id, file) is null)
            {
                errors.Add($"question '{q.Id}': the file \"{file}\" is not among the section's materials; use insufficient and ask for the upload");
                verdict = AnswerVerdict.Insufficient;
            }
            if (verdict == AnswerVerdict.Used && IsNonAnswer(q.Answer!) && Statement(q) == q.Answer)
            {
                errors.Add($"question '{q.Id}': the answer \"{q.Answer}\" does not give the information; use insufficient and ask a follow-up");
                verdict = AnswerVerdict.Insufficient;
            }
            if (verdict != AnswerVerdict.Used && follow.Length == 0)
            {
                errors.Add($"question '{q.Id}': {verdict} needs a followUp question");
                follow = $"Could you be more specific: {q.Text}";
            }
            if (note.Length == 0)
            {
                errors.Add($"question '{q.Id}': note is required (one sentence for the user)");
                note = verdict == AnswerVerdict.Used ? "Used in the proposed change." : "Not enough to update the section; a follow-up was asked.";
            }
            // A partial answer is used for what it gives; the follow-up asks only for the rest.
            SectionQuestion? form = null;
            if (follow.Length > 0 && el.TryGetProperty("followUpForm", out var fe) && fe.ValueKind == JsonValueKind.Object)
            {
                form = new SectionQuestion { Text = follow, ItemKey = q.ItemKey };
                formEls.Add((form, fe));
            }
            reviews.Add(new Review(q.Id, verdict, note, follow.Length == 0 ? null : follow, form));
        }

        // Only answers judged "used" may be cited; "don't know" can never source an item. "Yes" to a confirm states the suggestion.
        var usedQs = reviews.Where(r => r.Verdict == AnswerVerdict.Used).Select(r => pending.First(q => q.Id == r.QuestionId)).ToList();
        var usedTexts = usedQs.Select(q => q.Answer!).Concat(usedQs.Where(q => Statement(q) != q.Answer).Select(Statement)).ToList();
        var check = new GroundingCheck(ctx, usedTexts, s.Id, pb?.DecisionItems, expertQuoteRequired: true);
        var forms = new QuestionForms.Reader(ctx, new GroundingCheck(ctx, usedTexts, s.Id), figures.Dates);
        foreach (var (form, fe) in formEls) forms.Apply(fe, form);
        var updates = new List<ItemUpdate>();
        if (args.TryGetProperty("itemUpdates", out var ups) && ups.ValueKind == JsonValueKind.Array)
            foreach (var u in ups.EnumerateArray())
            {
                var key = AgentLoop.Str(u, "key");
                var item = s.Items.FirstOrDefault(i => i.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
                if (item is null) { errors.Add($"unknown item key '{key}'"); continue; }
                if (item.State == ItemState.Approved) { errors.Add($"item '{key}' is approved by the expert; do not change it"); continue; }
                if (updates.Any(x => x.Key == item.Key)) { errors.Add($"item '{key}' listed twice"); continue; }
                var (state, itemNote, sources) = check.CheckItem(u, item.Key);
                var reason = AgentLoop.Str(u, "reason").Trim();
                if (reason.Length == 0) { errors.Add($"item '{key}': reason is required (one sentence for the user)"); reason = itemNote ?? "Based on the expert's answer"; }
                if (state == item.State && sources.Count == 0) continue;   // no real change
                updates.Add(new ItemUpdate { Key = item.Key, State = state, Note = itemNote, Sources = sources, Reason = reason });
            }
        errors.AddRange(check.Errors);

        var newContent = AgentLoop.Str(args, "newContent");
        if (reviews.Any(r => r.Verdict == AnswerVerdict.Used) && string.IsNullOrWhiteSpace(newContent) && updates.Count == 0)
            errors.Add("an answer is used but neither newContent nor itemUpdates change anything");

        // Numbers, dates and requirement IDs in the new content: from a source, a used answer or a declared calculation.
        var fig = PatchFigures.Check(newContent, args, figures.Corpus.Concat(usedTexts).ToList(), [], figures.Dates, figures.Language, final);
        errors.AddRange(fig.Errors);
        newContent = fig.Content ?? newContent;

        var cross = new List<(string, string)>();
        if (args.TryGetProperty("crossSectionNotes", out var cn) && cn.ValueKind == JsonValueKind.Array)
            foreach (var c in cn.EnumerateArray())
            {
                var key = AgentLoop.Str(c, "sectionKey");
                var note = AgentLoop.Str(c, "note").Trim();
                if (!otherKeys.Contains(key)) { errors.Add($"crossSectionNotes: unknown section key '{key}'"); continue; }
                if (note.Length > 0) cross.Add((key, note));
            }

        var summary = AgentLoop.Str(args, "summary").Trim();
        if (summary.Length == 0) summary = "Update based on expert answers";
        if (final && fig.Note() is { } figNote) summary += $" ({figNote})";
        return new ReviewResult(reviews, newContent, updates, summary, cross, fig, forms.Dropped);
    }

    private static readonly string SystemPrompt = """
You are the Proposal Manager review agent. Experts of our bid team answered questions about ONE section of a proposal that answers
a customer RFP. You review every answer and turn the usable ones into ONE proposed change of the section. You never apply
anything yourself: the section owner accepts or rejects your change.

For each answer decide a verdict:
- "used": the answer gives the fact or decision the question asked for and fits the RFP, the knowledge base and the section.
- "insufficient": it does not really answer ("I don't know", "no", "not decided yet", vague, only half of what was asked).
- "conflict": it contradicts the RFP, the knowledge base, the current content or another answer.
note: ONE plain sentence for the user saying what you did with the answer and why, e.g.
  "Used: the total of EUR 1.35 M is now in the price table." / "Not enough: no figure was given, so I asked for the total price."
A PARTIAL answer (some of what was asked) is "used": work in what it gives and ask a followUp only for the rest. Never
  discard the known part because something is missing.
followUp (required for insufficient and conflict, optional for used when part is still open): ONE concrete question for ONE
  missing fact that the same expert can answer in one click or one sentence.
  For a conflict, name both sides ("The RFP says 30 June 2027, your answer says 1 September 2027 — which date do we commit to?").
followUpForm: the closed form of the follow-up (kind confirm / choice / number / upload / text, options, suggestion,
  suggestionSource, unit), see "Question form" below. Do not repeat a question that is still open.

How answers come in (closed-form questions; the task shows each question's form):
- confirm: the answer is the suggestion text (or "yes") = the expert confirms the suggestion; anything else is their correction.
- choice: the answer is the chosen option, or free text for "other".
- number: the value with its unit.
- upload: "uploaded: <file name>"; the file is a material of this section, its text is in the task (read_materials for more).
  Cite it as kind "material" with a verbatim quote from the file; figures from the file count as sourced.

newContent: the FULL markdown body of the section with the used answers woven in (replace the matching **[TBD …]**
placeholders, keep everything else as it is). Omit it when no answer is used.
itemUpdates: only items whose state changes because of the used answers, each with
  - state (missing | drafted | sourced), note, reason (one sentence for the user, e.g. "total price from Jiří Baláš's answer"),
  - sources: cite an answer as { kind: "expert", ref: "expert:<name of who answered>", quote: <a verbatim part of the answer> }.
An answer that says "don't know", "no" or "not decided" never makes an item sourced. Decision items need a KB, material or
expert source; an expert answer that states the decision is such a source.
crossSectionNotes: when a used answer affects another section (price, dates, team, scope, legal position), add
{ sectionKey, note } so that section's owner can follow up.
summary: one sentence describing the proposed change.

Never invent anything beyond the answers, the RFP, the knowledge base and the current content. Never state readiness
percentages.
Figures in newContent: every number, amount, percentage, date and requirement ID must come from a used answer, the RFP,
the knowledge base, the sections this one builds on or the current content. The engine checks this deterministically.
A figure you calculated (a total, a price incl. VAT, a monthly fee x 24) goes into derivedFigures with the arithmetic over
source numbers. A figure from an answer judged insufficient or conflict is not a source: keep **[TBD: ...]** there.
When the task contains an RFP brief, use its requirement IDs exactly and keep to its submission rules and constraints. Write the section content in the RFP language; notes and follow-up questions in the language of the answers.
Use search_knowledge / read_rfp only if you need to check an answer. Then call submit_review once.

%QUESTION_FORM%
""".Replace("%QUESTION_FORM%", QuestionForms.PromptRules);

    private static readonly string ReviewSchema = """
{"type":"object","properties":{
 "reviews":{"type":"array","items":{"type":"object","properties":{
   "questionId":{"type":"string"},
   "verdict":{"type":"string","enum":["used","insufficient","conflict"]},
   "note":{"type":"string","description":"One sentence for the user: what you did with the answer and why."},
   "followUp":{"type":"string","description":"Required for insufficient / conflict; for a partial used answer the open rest. One fact."},
   "followUpForm":{"type":"object","description":"closed form of the follow-up","properties":{%QUESTION_FORM%}}},"required":["questionId","verdict","note"]}},
 "newContent":{"type":"string","description":"Full new markdown body of the section, or omit."},
 "itemUpdates":{"type":"array","items":{"type":"object","properties":{
   "key":{"type":"string"},
   "state":{"type":"string","enum":["missing","drafted","sourced"]},
   "note":{"type":"string"},
   "reason":{"type":"string","description":"One sentence for the user: why this change."},
   "sources":{"type":"array","items":{"type":"object","properties":{
     "kind":{"type":"string","enum":["expert","rfp","material","kb_document","kb_project"]},
     "ref":{"type":"string"},"quote":{"type":"string"}},"required":["kind","ref"]}}},
   "required":["key","state","reason"]}},
 "summary":{"type":"string"},
 "derivedFigures":{"type":"array","description":"Figures in newContent you calculated from source numbers.","items":{"type":"object","properties":{
   "value":{"type":"string","description":"the figure as it appears in the content, e.g. 1350000"},
   "expression":{"type":"string","description":"arithmetic over plain source numbers, e.g. 450000 + 520000 + 380000 or 12500 * 24"}},"required":["value","expression"]}},
 "crossSectionNotes":{"type":"array","items":{"type":"object","properties":{
   "sectionKey":{"type":"string"},"note":{"type":"string"}},"required":["sectionKey","note"]}}},
 "required":["reviews","summary"]}
""".Replace("%QUESTION_FORM%", QuestionForms.FormProperties);

    private static string BuildTask(Section s, SectionConfig? cfg, Playbook? pb, List<SectionQuestion> pending, KnowledgeContext ctx,
        List<(string Key, string Title, int Readiness)> others)
    {
        var sb = new StringBuilder();
        var p = ctx.Project;
        sb.AppendLine($"Project: {p.Name} for {p.Customer}" + (p.Deadline is { } d ? $", deadline {d:yyyy-MM-dd}" : ""));
        sb.AppendLine($"Section {s.Number} \"{s.Title}\" (key {s.ConfigKey}, version {s.Version}).");
        if (cfg is not null) sb.AppendLine($"What it must contain: {cfg.Content}");
        sb.AppendLine($"RFP language: {SectionDrafter.DetectLanguage(string.Join("\n", ctx.RfpFiles.Select(f => f.Text)))}");
        if (pb is not null) sb.AppendLine("\n" + SectionDrafter.PlaybookBlock(pb));
        if (FigureSources.BriefBlock(p) is { } brief) sb.AppendLine("\n" + brief);

        sb.AppendLine("\nChecklist items (key · state · note):");
        foreach (var i in s.Items)
            sb.AppendLine($"- {i.Key}{(pb?.DecisionItems.Contains(i.Key) == true ? " [decision item]" : "")} (weight {i.Weight}) {i.Text} · {i.State}{(i.Note is null ? "" : " · " + i.Note)}");

        sb.AppendLine("\nAnswers to review:");
        foreach (var q in pending)
        {
            sb.AppendLine($"- questionId {q.Id}{(q.ItemKey is null ? "" : $" (item {q.ItemKey})")}{(q.FollowUpOf is null ? "" : $" (follow-up of {q.FollowUpOf})")}");
            sb.AppendLine($"  Question: {q.Text}");
            if (q.Kind != QuestionKind.Text) sb.AppendLine($"  Form: {QuestionForms.FormLine(q)}");
            sb.AppendLine($"  Answered by {q.AnsweredBy ?? "an expert"}: {q.Answer}");
            if (Statement(q) != q.Answer) sb.AppendLine($"  = the expert confirms the suggestion: {Statement(q)}");
            if (QuestionForms.UploadedFile(q.Answer) is { } file)
                sb.AppendLine(QuestionForms.UploadedMaterial(ctx, s.Id, file) is { } m
                    ? $"  Uploaded file material:{m.Id} {m.FileName} ({m.Text.Length} chars):\n<<<\n{EventWriter.Trim(m.Text, 6000)}\n>>>"
                    : $"  The file \"{file}\" is NOT among this section's materials (upload missing or failed).");
        }
        var open = s.Questions.Where(q => q.Status == "open").ToList();
        if (open.Count > 0)
        {
            sb.AppendLine("\nOther open questions (do not repeat them as follow-ups):");
            foreach (var q in open) sb.AppendLine($"- {q.Text}{(q.ItemKey is null ? "" : $" (item {q.ItemKey})")}{(q.Kind == QuestionKind.Text ? "" : $" [{q.Kind}]")}");
        }
        var earlier = s.Questions.Where(q => q.Status == "answered" && q.AgentVerdict is not null && q.AgentVerdict != AnswerVerdict.Pending).ToList();
        if (earlier.Count > 0)
        {
            sb.AppendLine("\nEarlier answers (already reviewed, for consistency):");
            foreach (var q in earlier) sb.AppendLine($"- {q.Text} → {q.AnsweredBy}: {q.Answer} [{q.AgentVerdict}]");
        }
        sb.AppendLine("\nOther sections of the proposal (for crossSectionNotes): " + string.Join(", ", others.Select(o => $"{o.Key} ({o.Title})")));
        sb.AppendLine($"\nCurrent content:\n<<<\n{(s.Content.Length == 0 ? "(empty)" : EventWriter.Trim(s.Content, 9000))}\n>>>");
        return sb.ToString();
    }
}
