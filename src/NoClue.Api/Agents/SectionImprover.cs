using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using NoClue.Api.Data;
using NoClue.Api.Eval;

namespace NoClue.Api.Agents;

/// <summary>
/// "Improve with AI" (workspace W5). One round: score the section (a fresh stored score is reused), then ONE agent run
/// triages the judge's findings — style / structure / length and compliance it can fix from existing sources go into
/// ONE proposed patch (origin <c>improve</c>, checked like the assistant's patches), missing facts become at most 3
/// closed-form questions to the section owner (one fact each, through <see cref="QuestionForms"/>), decisions are
/// surfaced to the bid manager. Nothing is applied: the expert accepts or rejects the patch; accepting it re-scores.
/// Stop rule: when the score gained less than <see cref="MinGain"/> points over the last two rounds the round does not
/// run and the expert gets the open points instead.
/// </summary>
public sealed partial class SectionImprover(IServiceScopeFactory scopes, SectionScorer scorer, EventWriter events, IWebHostEnvironment env,
    IHostApplicationLifetime life, ILogger<SectionImprover> log)
{
    public const int MaxQuestionsPerRound = 3;
    public const int MinGain = 3;

    public static class Outcomes
    {
        public const string Fixed = "fixed", Question = "question", Decision = "decision", Skipped = "skipped";
        public static readonly string[] All = [Fixed, Question, Decision, Skipped];
    }

    public sealed record StopDecision(bool Stop, string? Message, List<string> OpenPoints);

    // ---------- stop rule ----------

    /// <summary>
    /// Stops when the last two finished rounds since the last (re-)draft gained less than <see cref="MinGain"/> points
    /// together: <c>current.Overall − ScoreBefore(round before last) &lt; 3</c> (a null overall counts as 0).
    /// </summary>
    public static async Task<StopDecision> StopCheckAsync(NoClueDb db, Section s, SectionAiScore current)
    {
        var lastDraft = await db.SectionRevisions.AsNoTracking().Where(r => r.SectionId == s.Id && r.Origin == RevisionOrigin.Draft)
            .MaxAsync(r => (DateTime?)r.CreatedAt);
        var rounds = await db.SectionImproveRounds.AsNoTracking()
            .Where(r => r.SectionId == s.Id && r.Status == ImproveStatus.Done && (lastDraft == null || r.CreatedAt > lastDraft))
            .OrderByDescending(r => r.Id).Take(2).ToListAsync();
        if (rounds.Count < 2) return new StopDecision(false, null, []);
        var from = rounds[1].ScoreBefore ?? 0;
        var now = current.Overall ?? 0;
        if (now - from >= MinGain) return new StopDecision(false, null, []);
        var points = OpenPoints(s, current);
        var message = $"AI cannot improve this much further (AI score {from} → {now} over the last two rounds) — open points for the expert: " +
                      (points.Count == 0 ? "none left from the judge" : string.Join("; ", points));
        return new StopDecision(true, message, points);
    }

    /// <summary>What only the expert can still close: open questions (by points), decisions, missing facts, compliance gaps.</summary>
    public static List<string> OpenPoints(Section s, SectionAiScore score)
    {
        var list = new List<string>();
        list.AddRange(s.Questions.Where(q => q.Status == "open").OrderByDescending(q => q.Points).Take(3).Select(q => $"answer \"{EventWriter.Trim(q.Text, 110)}\""));
        list.AddRange(score.Findings.Where(f => f.Kind == "decision").Select(f => "decide: " + EventWriter.Trim(f.Text, 130)));
        list.AddRange(score.Findings.Where(f => f.Kind is "missing-fact" or "compliance").Select(f => EventWriter.Trim(f.Text, 130)));
        return list.Distinct().Take(6).ToList();
    }

    // ---------- start ----------

    /// <summary>Starts the round in the background. The caller has created the round and holds the section (<see cref="SectionScorer.TryEnter"/>).</summary>
    public void Start(int roundId, int sectionId, string author)
    {
        _ = Task.Run(async () =>
        {
            var usage = new LlmUsage();
            MeteredLlmClient.Current = usage;
            try { await RunAsync(roundId, sectionId, author, usage, life.ApplicationStopping); }
            catch (Exception ex)
            {
                log.LogError(ex, "Improve round {Round} of section {Id} failed", roundId, sectionId);
                await FinishAsync(roundId, ImproveStatus.Failed, $"Improve with AI failed: {EventWriter.Trim(ex.Message, 200)}", usage);
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<NoClueDb>();
                var s = await db.Sections.AsNoTracking().FirstOrDefaultAsync(x => x.Id == sectionId);
                if (s is not null) await events.WriteAsync(s.ProjectId, s.Id, "error", $"{s.Title} · Improve with AI failed: {EventWriter.Trim(ex.Message, 300)}");
                await AgentStatus.SetAsync(scopes, sectionId, AgentStates.Idle, "Improve with AI failed");
            }
            finally
            {
                MeteredLlmClient.Current = null;
                scorer.Leave(sectionId);
            }
        });
    }

    private async Task FinishAsync(int roundId, string status, string message, LlmUsage usage, Action<SectionImproveRound>? more = null)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NoClueDb>();
        var r = await db.SectionImproveRounds.FirstAsync(x => x.Id == roundId);
        r.Status = status;
        r.Message = message;
        r.FinishedAt = DateTime.UtcNow;
        lock (usage) { r.LlmCalls = usage.Calls; r.TokensIn = usage.TokensIn; r.TokensOut = usage.TokensOut; }
        more?.Invoke(r);
        await db.SaveChangesAsync();
    }

    // ---------- one round ----------

    private async Task RunAsync(int roundId, int sectionId, string author, LlmUsage usage, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NoClueDb>();
        var s = await db.Sections.AsNoTracking().FirstAsync(x => x.Id == sectionId, ct);

        // 1. score: reuse a fresh one, else judge now (and apply the stop rule to the new score)
        await AgentStatus.SetAsync(scopes, sectionId, AgentStates.Working, "Improve with AI: scoring the section");
        var score = await db.SectionAiScores.AsNoTracking().Where(x => x.SectionId == sectionId).OrderByDescending(x => x.Id).FirstOrDefaultAsync(ct);
        var reused = score is not null && score.Version == s.Version;
        if (!reused)
        {
            score = await scorer.ScoreAsync(sectionId, ScoreTrigger.Improve, $"Improve with AI by {author}", null, ct);
            var stop = await StopCheckAsync(db, s, score);
            if (stop.Stop)
            {
                await FinishAsync(roundId, ImproveStatus.Stopped, stop.Message!, usage, r => { r.ScoreId = score.Id; r.ScoreBefore = score.Overall; r.OpenPoints = stop.OpenPoints; });
                await events.WriteAsync(s.ProjectId, s.Id, "result", $"{s.Title} · Improve with AI stopped: {EventWriter.Trim(stop.Message!, 500)}");
                await AgentStatus.SetAsync(scopes, sectionId, AgentStates.Idle, "AI cannot improve this much further");
                return;
            }
        }
        var findings = score!.Findings;
        if (findings.Count == 0)
        {
            await FinishAsync(roundId, ImproveStatus.Done, $"AI score {SectionScorer.Show(score.Overall)}: the judge has no findings, nothing to improve", usage,
                r => { r.ScoreId = score.Id; r.ScoreBefore = score.Overall; });
            await AgentStatus.SetAsync(scopes, sectionId, AgentStates.Idle, "Improve with AI: no findings");
            return;
        }

        // 2. one agent run over the findings
        await AgentStatus.SetAsync(scopes, sectionId, AgentStates.Working, $"Improve with AI: working on {findings.Count} findings");
        await events.WriteAsync(s.ProjectId, s.Id, "info", $"{s.Title} · Improve with AI ({author}) · AI score {SectionScorer.Show(score.Overall)}" +
            $"{(reused ? " (reused, version unchanged)" : "")} · {findings.Count} findings: {string.Join(", ", findings.GroupBy(f => f.Kind).Select(g => $"{g.Count()} {g.Key}"))}");
        var result = await ImproveAsync(db, scope.ServiceProvider.GetRequiredService<AgentLoop>(), s, score, ct);

        // 3. apply: patch proposed, questions added, decisions surfaced
        var section = await db.Sections.FirstAsync(x => x.Id == sectionId, ct);
        if (section.Version != s.Version)
        {
            await FinishAsync(roundId, ImproveStatus.Failed, $"The section changed while improving (v{s.Version} → v{section.Version}); start the round again.", usage,
                r => { r.ScoreId = score.Id; r.ScoreBefore = score.Overall; });
            await AgentStatus.SetAsync(scopes, sectionId, AgentStates.Idle, "Improve with AI: the section changed meanwhile");
            return;
        }
        var ctx = await KnowledgeContext.LoadAsync(db, section.ProjectId, ct);
        var outcomes = result.Outcomes;

        SectionPatch? patch = null;
        if (result.Content is not null)
        {
            var older = await db.SectionPatches.Where(p => p.SectionId == section.Id && p.Status == "proposed" && p.Origin == PatchOrigin.Improve).ToListAsync(ct);
            foreach (var o in older) { o.Status = "superseded"; o.DecidedBy = "Proposal Manager"; o.DecidedAt = DateTime.UtcNow; }
            patch = new SectionPatch
            {
                SectionId = section.Id, BaseVersion = section.Version, Origin = PatchOrigin.Improve,
                Summary = result.Summary, NewContent = result.Content, ItemUpdates = [],
            };
            db.SectionPatches.Add(patch);
        }

        // questions: one fact each, at most 3 per round, at most QuestionForms.MaxOpenPerDraft open, never one already asked
        var owner = ctx.Experts.FirstOrDefault(e => e.Id == section.OwnerExpertId)
                    ?? ctx.Experts.FirstOrDefault(e => e.Name.Equals(ctx.Project.OwnerName, StringComparison.OrdinalIgnoreCase));
        var open = section.Questions.Count(q => q.Status == "open");
        var allowed = Math.Max(0, Math.Min(MaxQuestionsPerRound, QuestionForms.MaxOpenPerDraft - open));
        var why = new Dictionary<int, string>();   // finding → why its question was not asked
        var fresh = new List<(SectionQuestion Q, int Finding)>();
        foreach (var (q, f) in result.Questions)
        {
            if (section.Questions.Any(x => QuestionForms.Duplicate(x, q))) why.TryAdd(f, "already asked");
            else fresh.Add((q, f));
        }
        var (kept, merged, leftOut) = QuestionForms.Limit(fresh.Select(x => x.Q).ToList(), section.Items, allowed);
        foreach (var q in merged) why.TryAdd(fresh.First(x => x.Q == q).Finding, "same fact as another question of this round");
        foreach (var q in leftOut)
            why.TryAdd(fresh.First(x => x.Q == q).Finding,
                allowed < MaxQuestionsPerRound ? $"{open} questions already open (max {QuestionForms.MaxOpenPerDraft})" : $"left for a later round (max {MaxQuestionsPerRound} per round)");
        var asked = kept.Select(q => fresh.First(x => x.Q == q).Finding).ToHashSet();
        foreach (var (f, reason) in why.Where(x => !asked.Contains(x.Key))) outcomes = Mark(outcomes, f, Outcomes.Skipped, reason);
        foreach (var q in kept)
        {
            q.AssigneeExpertId = owner?.Id;
            q.AssigneeReason = "Improve with AI: a fact the client's evaluator misses";
        }
        section.Questions.AddRange(kept);
        section.UpdatedAt = DateTime.UtcNow;
        Readiness.Apply(section);
        await db.SaveChangesAsync(ct);
        string? taskNote = null;
        if (kept.Count > 0 && owner is not null)
        {
            taskNote = await QuestionTasks.SyncAsync(db, section, owner.Id);
            await db.SaveChangesAsync(ct);
        }

        // decisions for the bid manager (project owner): an event each, an expectation of state decision (W2) from the round
        var decisions = result.Decisions.Distinct(StringComparer.OrdinalIgnoreCase).Take(5).ToList();
        var bidManager = string.IsNullOrWhiteSpace(ctx.Project.OwnerName) ? "the bid manager" : ctx.Project.OwnerName;
        foreach (var d in decisions)
            await events.WriteAsync(section.ProjectId, section.Id, "info", $"{section.Title} · decision for the bid manager ({bidManager}): {d}");
        foreach (var q in kept)
            await events.WriteAsync(section.ProjectId, section.Id, "info", $"{section.Title} · Improve with AI asks {owner?.Name ?? "the owner"} ({q.Kind}, {q.Points} pts): {q.Text}");
        if (result.Notes.Count > 0)
            await events.WriteAsync(section.ProjectId, section.Id, "info", $"{section.Title} · Improve with AI checks: {EventWriter.Trim(string.Join("; ", result.Notes), 700)}");

        var fixedN = outcomes.Count(o => o.Outcome == Outcomes.Fixed);
        var parts = new List<string>();
        if (patch is not null) parts.Add($"change #{patch.Id} with {fixedN} fix{(fixedN == 1 ? "" : "es")} waiting for acceptance");
        if (kept.Count > 0) parts.Add($"{kept.Count} question{(kept.Count == 1 ? "" : "s")} for {owner?.Name ?? "the owner"}");
        if (decisions.Count > 0) parts.Add($"{decisions.Count} decision{(decisions.Count == 1 ? "" : "s")} for {bidManager}");
        var skipped = outcomes.Count(o => o.Outcome == Outcomes.Skipped);
        if (skipped > 0) parts.Add($"{skipped} finding{(skipped == 1 ? "" : "s")} skipped");
        var message = parts.Count == 0 ? "Nothing the AI can improve from the sources it has" : string.Join(", ", parts);
        message = char.ToUpperInvariant(message[0]) + message[1..];
        lock (usage) message += $" · {usage.Calls} LLM calls";

        await FinishAsync(roundId, ImproveStatus.Done, message, usage, r =>
        {
            r.ScoreId = score.Id;
            r.ScoreBefore = score.Overall;
            r.PatchId = patch?.Id;
            r.Outcomes = outcomes;
            r.QuestionIds = kept.Select(q => q.Id).ToList();
            r.Decisions = decisions;
            r.OpenPoints = OpenPoints(section, score);
        });
        await events.WriteAsync(section.ProjectId, section.Id, "result", $"{section.Title} · Improve with AI · {message}" +
            (patch is null ? "" : $" · {EventWriter.Trim(patch.Summary, 300)}") + (taskNote is null ? "" : $" · task: {taskNote}"));
        await AgentStatus.SetAsync(scopes, sectionId, AgentStates.Idle, EventWriter.Trim("Improve with AI: " + message, 300));
    }

    private static List<ImproveOutcome> Mark(List<ImproveOutcome> list, int finding, string outcome, string what)
        => list.Select(o => o.Finding == finding && o.Outcome == Outcomes.Question ? o with { Outcome = outcome, What = what } : o).ToList();

    // ---------- the agent ----------

    private sealed record ImproveResult(string? Content, string Summary, List<ImproveOutcome> Outcomes, List<(SectionQuestion Q, int Finding)> Questions,
        List<string> Decisions, List<string> Notes);

    private async Task<ImproveResult> ImproveAsync(NoClueDb db, AgentLoop loop, Section s, SectionAiScore score, CancellationToken ct)
    {
        var ctx = await KnowledgeContext.LoadAsync(db, s.ProjectId, ct);
        var cfg = await db.SectionConfigs.AsNoTracking().FirstOrDefaultAsync(c => c.Key == s.ConfigKey, ct);
        var playbook = Playbooks.Get(env.ContentRootPath, s.ConfigKey);
        var brief = RfpBrief.FromJson(ctx.Project.RfpBrief);
        var outline = await db.Sections.AsNoTracking().Where(x => x.ProjectId == s.ProjectId && x.Included).ToListAsync(ct);
        var holder = AnalysisRunner.OwnsComplianceMatrix(s, outline);
        var materials = ctx.Materials.Where(m => m.SectionId == s.Id).ToList();
        var language = SectionDrafter.DetectLanguage(string.Join("\n", ctx.RfpFiles.Select(f => f.Text)));

        // sources: what the experts stated in usable answers (a bare "yes" to a confirm question states the suggestion)
        var usable = s.Questions.Where(q => q.Status == "answered" && q.Answer is not null
                                            && q.AgentVerdict is not (AnswerVerdict.Insufficient or AnswerVerdict.Conflict) && !AnswerReviewer.IsNonAnswer(q.Answer))
            .Select(QuestionForms.Statement).ToList();
        var corpus = FigureSources.Base(ctx);
        corpus.AddRange(await FigureSources.DependencyContentsAsync(db, s, cfg, playbook, ct));
        corpus.Add(s.Content);
        corpus.AddRange(usable);
        var dates = FigureSources.KnownDates(ctx);
        var criteriaWeight = QuestionForms.CriteriaWeight(ctx.Project, s.Id, brief);
        var findings = score.Findings;

        ImproveResult? result = null;
        var profile = new AgentProfile
        {
            Name = "improver",
            SystemPrompt = FullSystemPrompt,
            Tools = [
                SharedTools.SearchKnowledge(ctx, cfg is null ? playbook?.Inputs.Kb ?? [] : SectionDrafter.BoostTags(cfg, playbook)),
                SharedTools.ReadRfp(ctx),
                SharedTools.ReadMaterials(materials),
            ],
            TerminalTool = "submit_improvement",
            TerminalDescription = "Submit the outcome per finding, the ONE proposed change (full new content), the questions for our expert and the decisions for the bid manager. Ends the run.",
            TerminalSchema = Schema,
            MaxTurns = 8,
            OnTerminal = (args, attempt) =>
            {
                var errors = new List<string>();
                var r = Validate(args, s, findings, ctx, brief, holder, corpus, usable, dates, language, criteriaWeight, errors, final: attempt >= 2);
                if (errors.Count > 0 && attempt == 1) return Task.FromResult<string?>(string.Join("\n", errors.Select(e => "- " + e)));
                result = r with { Notes = [.. r.Notes, .. errors] };
                return Task.FromResult<string?>(null);
            },
        };
        var messages = new List<LlmMessage> { new("system", FullSystemPrompt), new("user", BuildTask(s, cfg, playbook, ctx, score, materials, language, holder)) };
        var run = await loop.RunAsync(profile, messages, s.ProjectId, s.Id, $"{s.Title} · improve", ct);
        if (!run.Finished || result is null) throw new InvalidOperationException("The improver did not submit a result.");
        return result;
    }

    private static ImproveResult Validate(JsonElement args, Section s, List<JudgeFinding> findings, KnowledgeContext ctx, RfpBrief? brief, bool holder,
        List<string> corpus, List<string> usable, List<DateOnly> dates, string language, double criteriaWeight, List<string> errors, bool final)
    {
        var notes = new List<string>();

        // outcome per finding (1-based)
        var byFinding = new Dictionary<int, (string Outcome, string What)>();
        if (args.TryGetProperty("outcomes", out var oa) && oa.ValueKind == JsonValueKind.Array)
            foreach (var el in oa.EnumerateArray())
            {
                var n = Int(el, "finding");
                var outcome = AgentLoop.Str(el, "outcome").Trim().ToLowerInvariant();
                var what = AgentLoop.Str(el, "what").Trim();
                if (n < 1 || n > findings.Count) { errors.Add($"outcomes: finding {n} does not exist (1..{findings.Count})"); continue; }
                if (!Outcomes.All.Contains(outcome)) { errors.Add($"finding {n}: outcome must be fixed, question, decision or skipped"); outcome = Outcomes.Skipped; }
                if (outcome == Outcomes.Question && findings[n - 1].Kind == "style") { errors.Add($"finding {n} is a style finding: fix it or skip it, never ask the expert about style"); outcome = Outcomes.Skipped; }
                if (outcome == Outcomes.Decision && findings[n - 1].Kind == "style") { errors.Add($"finding {n} is a style finding, not a decision: fix it or skip it"); outcome = Outcomes.Skipped; }
                if (outcome == Outcomes.Fixed && findings[n - 1].Kind == "decision") { errors.Add($"finding {n} is a decision: surface it to the bid manager (outcome decision), never decide it yourself"); outcome = Outcomes.Decision; }
                if (!byFinding.TryAdd(n, (outcome, what.Length == 0 ? outcome : what))) errors.Add($"finding {n} has more than one outcome");
            }
        else errors.Add("outcomes must be an array with one entry per finding");
        for (var n = 1; n <= findings.Count; n++)
            if (!byFinding.ContainsKey(n)) { errors.Add($"finding {n} has no outcome"); byFinding[n] = (Outcomes.Skipped, "not handled by the AI"); }

        // questions: one fact each
        var forms = new QuestionForms.Reader(ctx, new GroundingCheck(ctx, usable, s.Id), dates);
        var questions = new List<(SectionQuestion, int)>();
        if (args.TryGetProperty("questions", out var qa) && qa.ValueKind == JsonValueKind.Array)
            foreach (var el in qa.EnumerateArray())
            {
                var n = Int(el, "finding");
                var text = AgentLoop.Str(el, "text").Trim();
                if (text.Length == 0) continue;
                if (n < 1 || n > findings.Count) { errors.Add($"question \"{EventWriter.Trim(text, 60)}\": finding {n} does not exist"); continue; }
                if (text.Count(c => c == '?') > 1) errors.Add($"question \"{EventWriter.Trim(text, 60)}\" asks more than one thing: one fact per question");
                if (byFinding[n].Outcome != Outcomes.Question)
                {
                    if (byFinding[n].Outcome == Outcomes.Fixed) { errors.Add($"finding {n} is marked fixed but also has a question"); continue; }
                    byFinding[n] = (Outcomes.Question, byFinding[n].What);
                }
                var key = AgentLoop.Str(el, "itemKey").Trim();
                var item = s.Items.FirstOrDefault(i => i.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
                var q = new SectionQuestion { Text = text, ItemKey = item?.Key };
                forms.Apply(el, q);
                q.Points = QuestionForms.Points(q, s.Items, brief, criteriaWeight);
                questions.Add((q, n));
            }
        foreach (var (n, o) in byFinding.Where(x => x.Value.Outcome == Outcomes.Question).ToList())
            if (questions.All(x => x.Item2 != n)) { errors.Add($"finding {n}: outcome question but no question for it"); byFinding[n] = (Outcomes.Skipped, "no question formulated"); }
        notes.AddRange(forms.Dropped.Concat(forms.Notes).Select(x => "question form: " + x));

        // decisions for the bid manager
        var decisions = new List<string>();
        var decided = new HashSet<int>();
        if (args.TryGetProperty("decisions", out var da) && da.ValueKind == JsonValueKind.Array)
            foreach (var el in da.EnumerateArray())
            {
                var n = Int(el, "finding");
                var text = AgentLoop.Str(el, "text").Trim();
                if (text.Length == 0) continue;
                if (n >= 1 && n <= findings.Count)
                {
                    if (byFinding[n].Outcome == Outcomes.Fixed) { errors.Add($"finding {n} is marked fixed but also has a decision"); continue; }
                    byFinding[n] = (Outcomes.Decision, byFinding[n].What);
                    decided.Add(n);
                }
                decisions.Add(EventWriter.Trim(text, 200));
            }
        foreach (var n in byFinding.Where(x => x.Value.Outcome == Outcomes.Decision).Select(x => x.Key).ToList())
            if (!decided.Contains(n)) decisions.Add(EventWriter.Trim(findings[n - 1].Text, 200));   // the judge's words when the model gave none

        // the proposed change
        var content = AgentLoop.Str(args, "newContent").Trim();
        string? newContent = content.Length == 0 || Norm(content) == Norm(s.Content) ? null : content;
        var anyFixed = byFinding.Values.Any(v => v.Outcome == Outcomes.Fixed);
        if (anyFixed && newContent is null) errors.Add("findings are marked fixed but newContent is missing or unchanged");
        var dropReason = (string?)null;
        if (newContent is not null)
        {
            var fig = PatchFigures.Check(newContent, args, corpus, [], dates, language, final);
            errors.AddRange(fig.Errors);
            if (fig.Note() is { } fn) notes.Add(fn);
            newContent = fig.Content ?? newContent;

            // [TBD …] placeholders stay unless a source fills them. By distinct text: dropping a duplicate of a placeholder
            // that still occurs is fine (a style fix); a new placeholder offsets one that was reworded.
            var (gone, added) = PlaceholderDiff(s.Content, newContent);
            var removed = gone.Count - added;
            if (removed > 0)
            {
                var check = new GroundingCheck(ctx, usable, s.Id, expertQuoteRequired: true);
                var valid = 0;
                if (args.TryGetProperty("resolvedPlaceholders", out var ra) && ra.ValueKind == JsonValueKind.Array)
                    foreach (var el in ra.EnumerateArray())
                    {
                        if (!el.TryGetProperty("source", out var src) || src.ValueKind != JsonValueKind.Object) { errors.Add("resolvedPlaceholders: source is required"); continue; }
                        var (ok, err) = check.CheckSource(src);
                        if (ok is null) errors.Add($"resolvedPlaceholders \"{EventWriter.Trim(AgentLoop.Str(el, "placeholder"), 60)}\": {err}");
                        else valid++;
                    }
                if (removed > valid)
                {
                    var e = $"newContent removes {removed} [TBD …] placeholder{(removed == 1 ? "" : "s")} but only {valid} {(valid == 1 ? "is" : "are")} filled from a cited source " +
                            "(resolvedPlaceholders); keep every placeholder the sources do not fill — the expert answers those" +
                            (gone.Count == 0 ? "" : $". Placeholders of the current content missing in newContent: {string.Join(" · ", gone.Take(8).Select(g => $"\"{EventWriter.Trim(g, 120)}\""))}");
                    errors.Add(e);
                    dropReason ??= $"it removed {removed - valid} [TBD] placeholder(s) without a source";
                }
            }
            // the compliance matrix must not lose answered rows
            if (holder && ComplianceCheck.Applies(brief))
            {
                var cc = new ComplianceCheck(brief!, ownsMatrix: true, confirmed: false);
                var before = cc.Summarize(s.Content);
                var after = cc.Summarize(newContent);
                if (after.Answered < before.Answered || after.MustAnswered < before.MustAnswered)
                {
                    errors.Add($"newContent loses compliance matrix rows ({before.Answered} → {after.Answered} requirements answered, MUST {before.MustAnswered} → {after.MustAnswered}); keep every row");
                    dropReason ??= "it lost compliance matrix rows";
                }
            }
            // length: never push the part over its budget, never cut it to a fragment
            var oldPages = Budget.Pages(s.Content);
            var newPages = Budget.Pages(newContent);
            if (s.BudgetPages is { } bp && s.OutputForm == OutputForm.Document && newPages > bp + 0.25 && newPages > oldPages)
            {
                errors.Add($"newContent is ~{newPages:0.#} pages, over the budget of {bp} pages; shorten instead");
                dropReason ??= "it went over the length budget";
            }
            var shortens = findings.Any(f => f.Kind == "style" && LengthRx().IsMatch(f.Text));
            if (Budget.Words(newContent) < 0.6 * Budget.Words(s.Content) && !shortens)
            {
                errors.Add($"newContent has {Budget.Words(newContent)} words, the current content {Budget.Words(s.Content)}: return the FULL section, not a part of it");
                dropReason ??= "it dropped a large part of the section";
            }
        }
        if (final && dropReason is not null)
        {
            notes.Add($"proposed change dropped: {dropReason}");
            newContent = null;
            foreach (var n in byFinding.Where(x => x.Value.Outcome == Outcomes.Fixed).Select(x => x.Key).ToList())
                byFinding[n] = (Outcomes.Skipped, $"change dropped by the check: {dropReason}");
        }
        else if (newContent is null)
            foreach (var n in byFinding.Where(x => x.Value.Outcome == Outcomes.Fixed).Select(x => x.Key).ToList())
                byFinding[n] = (Outcomes.Skipped, "no change was proposed");

        var outcomes = byFinding.OrderBy(x => x.Key).Select(x =>
        {
            var f = findings[x.Key - 1];
            return new ImproveOutcome(x.Key, f.Kind, f.Text, x.Value.Outcome, EventWriter.Trim(x.Value.What, 200));
        }).ToList();

        // summary: what changed and which finding each change answers
        var summary = AgentLoop.Str(args, "summary").Trim();
        if (summary.Length == 0) summary = "Improve with AI";
        var fixedList = outcomes.Where(o => o.Outcome == Outcomes.Fixed).ToList();
        if (fixedList.Count > 0)
            summary = $"{summary.TrimEnd('.')} — " + string.Join("; ", fixedList.Select(o => $"{o.What.TrimEnd('.')} (finding {o.Finding}, {o.Kind})"));
        var figNote = notes.FirstOrDefault(n => n.StartsWith("unverified figures", StringComparison.Ordinal));
        if (figNote is not null) summary += $" ({figNote})";
        return new ImproveResult(newContent, summary, outcomes, questions, decisions, notes);
    }

    /// <summary>Distinct placeholder texts of the old content the new content no longer has, and the number of new ones.</summary>
    private static (List<string> Gone, int Added) PlaceholderDiff(string oldContent, string newContent)
    {
        static HashSet<string> Set(string c) => TbdRx().Matches(c).Select(m => Norm(m.Value)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var before = Set(oldContent);
        var after = Set(newContent);
        return (before.Where(t => !after.Contains(t)).ToList(), after.Count(t => !before.Contains(t)));
    }

    private static int Int(JsonElement el, string name)
        => el.ValueKind == JsonValueKind.Object && el.TryGetProperty(name, out var v)
            ? v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), out var m) ? m : 0
            : 0;

    private static string Norm(string s) => SpaceRx().Replace(s, " ").Trim();

    [GeneratedRegex(@"\[TBD[^\]]*\]", RegexOptions.IgnoreCase)] private static partial Regex TbdRx();
    [GeneratedRegex(@"\s+")] private static partial Regex SpaceRx();
    [GeneratedRegex(@"(?i)(too long|length|shorten|concise|verbose|duplicat|repeti|redundan|page limit|budget)")] private static partial Regex LengthRx();

    // ---------- prompt ----------

    private const string SystemPrompt = """
You are the Proposal Manager improver. The client's evaluation committee (the judge) scored ONE part of our bid proposal and listed
numbered findings. You work through every finding and give it exactly one outcome:
- "fixed": you fix it in the ONE proposed change (newContent). Use this for style, structure, duplication, length, tone
  and client terminology, and for compliance or missing-fact findings ONLY when the RFP, the knowledge base, the
  materials or the expert answers already give what is needed (look it up with search_knowledge / read_rfp /
  read_materials).
- "question": a fact only our expert knows (a figure of ours, a name, a date we commit to, a reference, a document).
  Ask the section owner ONE question per fact — never "A, B and C?". At most 3 questions in total; ask the most
  valuable facts first. Never repeat a question that was already asked (the list is in the task); skip it instead.
- "decision": a position or choice only the bid manager can take (price strategy, a commitment, an exception, a
  deviation from the RFP). Write it as one short line in decisions ("Decide whether we offer the 24/7 support the RFP
  asks for or 8-18 h"). Never decide it yourself.
- "skipped": with the reason in what (already asked, needs a document we do not have, the judge is wrong because …).
what: one line for the expert — for fixed, what you changed ("merged the two overview paragraphs into one").

Rules for newContent (the FULL markdown body of the section, in the language of the current content):
- Never invent facts, numbers, prices, names, dates, certificates or references. Every number, amount, percentage, date
  and requirement ID must come from the RFP, the knowledge base, the materials, the expert answers, the sections this one
  builds on or the current content; the engine checks this. A figure you calculated goes into derivedFigures.
- Keep every **[TBD …]** placeholder that no source fills; the expert answers those. When a source fills one, list it in
  resolvedPlaceholders with the source (rfp / material / expert with a verbatim quote, kb_document / kb_project ref).
- Keep everything that is correct and answers the client; keep every row of a compliance matrix; stay within the length
  budget; keep the headings the instructions or the playbook require.
- Return the whole section, not a fragment. Omit newContent when nothing is fixed.
summary: one sentence on the change as a whole (the engine appends the list of fixes with their finding numbers).

%QUESTION_FORM%
Call submit_improvement once.
""";

    private static readonly string FullSystemPrompt = SystemPrompt.Replace("%QUESTION_FORM%", QuestionForms.PromptRules);

    private static readonly string Schema = """
{"type":"object","properties":{
 "outcomes":{"type":"array","description":"exactly one per finding","items":{"type":"object","properties":{
   "finding":{"type":"integer"},"outcome":{"type":"string","enum":["fixed","question","decision","skipped"]},
   "what":{"type":"string","description":"one line: what you changed / why skipped"}},"required":["finding","outcome","what"]}},
 "summary":{"type":"string"},
 "newContent":{"type":"string","description":"FULL new markdown body of the section; omit when nothing is fixed"},
 "derivedFigures":{"type":"array","items":{"type":"object","properties":{
   "value":{"type":"string"},"expression":{"type":"string"}},"required":["value","expression"]}},
 "resolvedPlaceholders":{"type":"array","description":"[TBD …] placeholders you replaced, each with the source that fills it","items":{"type":"object","properties":{
   "placeholder":{"type":"string"},
   "source":{"type":"object","properties":{"kind":{"type":"string","enum":["rfp","material","kb_document","kb_project","expert"]},
     "ref":{"type":"string"},"quote":{"type":"string"}},"required":["kind","ref"]}},"required":["placeholder","source"]}},
 "questions":{"type":"array","description":"max 3, one fact each","items":{"type":"object","properties":{
   "finding":{"type":"integer"},"text":{"type":"string"},"itemKey":{"type":"string","description":"checklist item the answer closes, if any"},
   %FORM%},"required":["finding","text","kind"]}},
 "decisions":{"type":"array","items":{"type":"object","properties":{
   "finding":{"type":"integer"},"text":{"type":"string"}},"required":["finding","text"]}}},
 "required":["outcomes","summary"]}
""".Replace("%FORM%", QuestionForms.FormProperties);

    private static string BuildTask(Section s, SectionConfig? cfg, Playbook? pb, KnowledgeContext ctx, SectionAiScore score, List<ProjectFile> materials,
        string language, bool holder)
    {
        var sb = new StringBuilder();
        var p = ctx.Project;
        sb.AppendLine($"Project: {p.Name} for {p.Customer}" + (p.Deadline is { } d ? $", deadline {d:yyyy-MM-dd}" : ""));
        sb.AppendLine($"Part {s.Number} \"{s.Title}\" (type {s.ConfigKey}{(s.OutputForm == OutputForm.Slides ? ", delivered as slides" : "")}, version {s.Version}). RFP language: {language}.");
        if (cfg is not null) sb.AppendLine($"What it must contain: {cfg.Content}");
        if (!string.IsNullOrWhiteSpace(s.RfpRef)) sb.AppendLine($"RFP point it answers: {s.RfpRef}");
        if (!string.IsNullOrWhiteSpace(s.Instructions)) sb.AppendLine($"Instructions of the bid manager (override the playbook): {s.Instructions}");
        if (Budget.DrafterLine(s) is { } budget) sb.AppendLine(budget + $" Current length ~{Budget.Pages(s.Content):0.#} pages.");
        if (holder) sb.AppendLine("This part holds the compliance matrix: every requirement row must stay.");
        if (pb is not null) sb.AppendLine("\n" + SectionDrafter.PlaybookBlock(pb));
        if (FigureSources.BriefBlock(p) is { } brief) sb.AppendLine("\n" + brief);

        sb.AppendLine("\nChecklist items (key · state):");
        foreach (var i in s.Items) sb.AppendLine($"- {i.Key} · {i.Text} · {i.State}");
        if (s.Questions.Count > 0)
        {
            sb.AppendLine("\nQuestions already asked (never ask them again):");
            foreach (var q in s.Questions)
                sb.AppendLine($"- [{q.Status}] {q.Text}" + (q.Answer is null ? "" : $" → {q.AnsweredBy}: {QuestionForms.Statement(q)}{(q.AgentVerdict is null ? "" : $" [{q.AgentVerdict}]")}"));
        }
        sb.AppendLine(materials.Count == 0 ? "\nNo materials uploaded for this part." : "\nMaterials of this part (read_materials): " + string.Join(", ", materials.Select(m => $"material:{m.Id} {m.FileName}")));

        sb.AppendLine($"\nTHE JUDGE'S SCORE: {SectionScorer.Show(score.Overall)} / 100");
        foreach (var c in score.PerCriterion.Where(c => c.Applicable))
            sb.AppendLine($"- {c.CriterionId} {c.Criterion}: {c.Score}/5 — {c.Rationale}" + (c.WhereWeLosePoints.Count == 0 ? "" : " · loses points: " + string.Join("; ", c.WhereWeLosePoints)));
        sb.AppendLine("\nFINDINGS (give each exactly one outcome):");
        for (var n = 0; n < score.Findings.Count; n++)
        {
            var f = score.Findings[n];
            sb.AppendLine($"{n + 1}. [{f.Kind}] {f.Text}" + (f.Quote is null ? "" : $" — quote: \"{EventWriter.Trim(f.Quote, 200)}\""));
        }
        sb.AppendLine($"\nCURRENT CONTENT:\n<<<\n{(s.Content.Length == 0 ? "(empty)" : EventWriter.Trim(s.Content, 30_000))}\n>>>");
        return sb.ToString();
    }
}
