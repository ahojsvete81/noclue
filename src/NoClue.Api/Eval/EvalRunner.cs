using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NoClue.Api.Agents;
using NoClue.Api.Data;
using NoClue.Api.Endpoints;

namespace NoClue.Api.Eval;

/// <summary>
/// The evaluation loop (DR-06). Per case, in the background: new project with the case's tender files → outline
/// proposed and confirmed → full analysis → rounds of "simulated expert answers the open questions from the hidden
/// truth → normal answer review → proposed patches accepted" → deterministic scores + LLM judge → report.
/// One run at a time; cases run one after another unless <c>parallel</c> is requested.
/// </summary>
public sealed class EvalRunner(
    IServiceScopeFactory scopes, EvalOptions options, AnalysisRunner analysis, OutlineService outline, AnswerReviewer reviewer,
    LlmOptions llm, IWebHostEnvironment env, IHostApplicationLifetime life, ILogger<EvalRunner> log)
{
    public const string Author = "Proposal Manager eval";
    private readonly ConcurrentDictionary<string, EvalRunReport> _active = new();
    private readonly Lock _save = new();

    public string Dir => string.IsNullOrWhiteSpace(options.Dir)
        ? Path.GetFullPath(Path.Combine(env.ContentRootPath, "..", "..", "data", "eval"))
        : Path.GetFullPath(options.Dir);

    private string RunsDir => Path.Combine(Dir, "runs");

    public List<EvalCase> Cases(out List<string> errors) => EvalCases.LoadAll(Dir, out errors);

    /// <summary>Starts a run over the given case ids (all cases when empty). Returns the run or an error message.</summary>
    public (EvalRunReport? Run, string? Error) Start(List<string>? caseIds, bool parallel)
    {
        if (!llm.Ready) return (null, "LLM is not configured.");
        if (!_active.IsEmpty) return (null, $"run {_active.Keys.First()} is still running");
        var all = Cases(out var errors);
        if (errors.Count > 0) return (null, "invalid case files: " + string.Join("; ", errors));
        var picked = caseIds is { Count: > 0 } ? all.Where(c => caseIds.Contains(c.Id, StringComparer.OrdinalIgnoreCase)).ToList() : all;
        var unknown = (caseIds ?? []).Where(id => all.All(c => !c.Id.Equals(id, StringComparison.OrdinalIgnoreCase))).ToList();
        if (unknown.Count > 0) return (null, $"unknown case(s): {string.Join(", ", unknown)}; cases are read from {EvalCases.CasesDir(Dir)}");
        if (picked.Count == 0) return (null, $"no cases in {EvalCases.CasesDir(Dir)}");
        foreach (var c in picked)
        {
            try { EvalCases.ResolveFiles(c, env.ContentRootPath); }
            catch (FileNotFoundException ex) { return (null, $"case {c.Id}: {ex.Message}"); }
        }

        var run = new EvalRunReport
        {
            Id = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"), Model = llm.Model, Rounds = options.Rounds,
            Cases = picked.Select(c => new EvalCaseReport { CaseId = c.Id, Name = c.Name }).ToList(),
        };
        if (!_active.TryAdd(run.Id, run)) return (null, "a run is already starting");
        _ = Task.Run(async () =>
        {
            var ct = life.ApplicationStopping;
            try
            {
                Directory.CreateDirectory(Path.Combine(RunsDir, run.Id));
                Save(run);
                if (parallel) await Task.WhenAll(picked.Select((c, i) => RunCaseSafeAsync(c, run.Cases[i], run, ct)));
                else for (var i = 0; i < picked.Count; i++) await RunCaseSafeAsync(picked[i], run.Cases[i], run, ct);
                run.Status = run.Cases.All(c => c.Status == "failed") ? "failed" : "done";
            }
            catch (Exception ex)
            {
                log.LogError(ex, "Eval run {Id} crashed", run.Id);
                run.Status = "failed";
            }
            finally
            {
                run.FinishedAt = DateTime.UtcNow;
                Save(run);
                _active.TryRemove(run.Id, out _);
            }
        });
        return (run, null);
    }

    public EvalRunReport? Get(string id)
    {
        if (_active.TryGetValue(id, out var r)) return r;
        var path = Path.Combine(RunsDir, Path.GetFileName(id), "report.json");
        return File.Exists(path) ? JsonSerializer.Deserialize<EvalRunReport>(File.ReadAllText(path), EvalRunReport.Json) : null;
    }

    public string? Summary(string id)
    {
        var path = Path.Combine(RunsDir, Path.GetFileName(id), "summary.md");
        return File.Exists(path) ? File.ReadAllText(path) : Get(id) is { } r ? EvalSummary.Markdown(r) : null;
    }

    public List<EvalRunReport> List()
    {
        var runs = new Dictionary<string, EvalRunReport>(_active);
        if (Directory.Exists(RunsDir))
            foreach (var dir in Directory.GetDirectories(RunsDir))
            {
                var id = Path.GetFileName(dir);
                if (runs.ContainsKey(id) || !File.Exists(Path.Combine(dir, "report.json"))) continue;
                try { runs[id] = JsonSerializer.Deserialize<EvalRunReport>(File.ReadAllText(Path.Combine(dir, "report.json")), EvalRunReport.Json)!; }
                catch (JsonException) { }
            }
        return runs.Values.OrderByDescending(r => r.StartedAt).ToList();
    }

    private void Save(EvalRunReport run)
    {
        lock (_save)
        {
            var dir = Path.Combine(RunsDir, run.Id);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "report.json"), JsonSerializer.Serialize(run, EvalRunReport.Json));
            File.WriteAllText(Path.Combine(dir, "summary.md"), EvalSummary.Markdown(run));
        }
    }

    private async Task RunCaseSafeAsync(EvalCase c, EvalCaseReport rep, EvalRunReport run, CancellationToken ct)
    {
        rep.Status = "running";
        rep.StartedAt = DateTime.UtcNow;
        MeteredLlmClient.Current = rep.Llm;   // flows into the outline / analysis tasks started from here
        try
        {
            await RunCaseAsync(c, rep, run, ct);
            rep.Status = "done";
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Eval case {Case} failed", c.Id);
            rep.Status = "failed";
            rep.Error = EventWriter.Trim(ex.Message, 400);
        }
        finally
        {
            MeteredLlmClient.Current = null;
            rep.Stage = null;
            rep.FinishedAt = DateTime.UtcNow;
            rep.DurationS = Math.Round((rep.FinishedAt.Value - rep.StartedAt!.Value).TotalSeconds);
            Save(run);
        }
    }

    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = "application/pdf",
        [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        [".md"] = "text/markdown",
        [".txt"] = "text/plain",
        [".csv"] = "text/csv",
    };

    private sealed record QaEntry(int Round, string Section, string Question, string AskedOf, string Answer, List<string> FactIds, string? Verdict, string? Note);

    private async Task RunCaseAsync(EvalCase c, EvalCaseReport rep, EvalRunReport run, CancellationToken ct)
    {
        var caseDir = Path.Combine(RunsDir, run.Id, c.Id);
        Directory.CreateDirectory(caseDir);

        // 1. Project with the tender files.
        rep.Stage = "creating the project";
        Save(run);
        int projectId;
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NoClueDb>();
            var meta = EvalCases.ResolveProject(c, env.ContentRootPath);
            var project = await ProjectEndpoints.CreateProjectAsync(db, new CreateProjectRequest($"[eval {run.Id}] {meta.Name}", meta.Customer, meta.Deadline, meta.OwnerName));
            foreach (var (path, name) in EvalCases.ResolveFiles(c, env.ContentRootPath))
                ProjectEndpoints.AddRfpFile(db, project.Id, name, await File.ReadAllBytesAsync(path, ct),
                    ContentTypes.GetValueOrDefault(Path.GetExtension(name), "application/octet-stream"), meta.OwnerName);
            await db.SaveChangesAsync(ct);
            projectId = project.Id;
        }
        rep.ProjectId = projectId;

        // 2. Outline: propose from the RFP, confirm as proposed (the bid manager accepts it).
        rep.Stage = "proposing the outline";
        Save(run);
        if (!outline.Start(projectId, c.OutlineInstructions, Author)) rep.Warnings.Add("outline proposal did not start");
        await WaitWhileAsync(() => outline.IsRunning(projectId), TimeSpan.FromMinutes(options.OutlineTimeoutMinutes), "outline proposal", ct);
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NoClueDb>();
            var project = await db.Projects.FirstAsync(p => p.Id == projectId, ct);
            if (project.OutlineStatus != OutlineStatus.Proposed)
                rep.Warnings.Add($"outline was not proposed (status {project.OutlineStatus}); the default outline is drafted");
            project.OutlineStatus = OutlineStatus.Confirmed;
            db.Log(projectId, null, $"{Author} confirmed the outline");
            await db.SaveChangesAsync(ct);
        }

        // 3. Analysis (RFP brief reused from the outline step, all included sections drafted).
        rep.Stage = "analysis";
        Save(run);
        if (!analysis.StartProject(projectId)) throw new InvalidOperationException("analysis did not start");
        await WaitWhileAsync(() => analysis.IsRunning(projectId), TimeSpan.FromMinutes(options.AnalysisTimeoutMinutes), "analysis", ct);
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NoClueDb>();
            var project = await db.Projects.AsNoTracking().FirstAsync(p => p.Id == projectId, ct);
            if (project.Status == ProjectStatus.Failed) throw new InvalidOperationException($"analysis failed: {project.Error}");
            if (project.Error is not null) rep.Warnings.Add($"analysis: {project.Error}");
            rep.AfterAnalysis = await SnapshotAsync(db, projectId, ct);
        }
        var afterAnalysisQuestions = rep.AfterAnalysis.OpenQuestions;

        // 4. Rounds: simulated expert → answer review → accept the proposed patches.
        var qa = new ConcurrentBag<QaEntry>();
        var revealed = new ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        for (var round = 1; round <= options.Rounds; round++)
        {
            List<int> sectionIds;
            using (var scope = scopes.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<NoClueDb>();
                sectionIds = (await db.Sections.AsNoTracking().Where(s => s.ProjectId == projectId && s.Included).OrderBy(s => s.Order).ToListAsync(ct))
                    .Where(s => s.Questions.Any(q => q.Status == "open")).Select(s => s.Id).ToList();
            }
            if (sectionIds.Count == 0) break;
            var stats = new RoundStats { Round = round, Sections = sectionIds.Count };
            rep.Rounds.Add(stats);
            rep.Stage = $"answer round {round}: {sectionIds.Count} parts";
            Save(run);
            await Parallel.ForEachAsync(sectionIds, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, options.Concurrency), CancellationToken = ct },
                async (sid, token) =>
                {
                    try { await AnswerSectionAsync(c, sid, round, stats, qa, revealed, token); }
                    // an LLM timeout surfaces as TaskCanceledException: only a real shutdown stops the case
                    catch (Exception ex) when (!token.IsCancellationRequested)
                    {
                        log.LogWarning(ex, "Eval round {Round} section {Id} failed", round, sid);
                        lock (stats) stats.ReviewErrors++;
                        lock (rep.Warnings) rep.Warnings.Add($"round {round}, section {sid}: {EventWriter.Trim(ex.Message, 200)}");
                    }
                });
            Save(run);
        }

        // 5. Scores.
        rep.RevealedFacts = revealed.Keys.Order().ToList();
        var entries = qa.ToList();
        await File.WriteAllTextAsync(Path.Combine(caseDir, "qa.md"), QaMarkdown(entries), ct);
        await ScoreCaseAsync(c, rep, run, projectId, afterAnalysisQuestions, entries.Count(e => e.FactIds.Count == 0), ct);
    }

    /// <summary>
    /// Scores of a finished case from the project in the database: final snapshot, outline coverage, questions, truth and
    /// traps (eval judge) and the criteria score (<see cref="SectionJudge"/> per part, aggregated). Also used by a rescore.
    /// </summary>
    private async Task ScoreCaseAsync(EvalCase c, EvalCaseReport rep, EvalRunReport run, int projectId, int afterAnalysisQuestions, int unknownAnswers, CancellationToken ct)
    {
        var caseDir = Path.Combine(RunsDir, run.Id, c.Id);
        Directory.CreateDirectory(caseDir);
        rep.Stage = "scoring";
        Save(run);
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NoClueDb>();
        var project = await db.Projects.AsNoTracking().FirstAsync(p => p.Id == projectId, ct);
        var all = await db.Sections.AsNoTracking().Where(s => s.ProjectId == projectId).OrderBy(s => s.Order).ToListAsync(ct);
        var included = all.Where(s => s.Included).ToList();
        var plan = OutlinePlan.FromJson(project.OutlinePlan);
        rep.Final = await SnapshotAsync(db, projectId, ct);
        rep.Outline = EvalScorer.Outline(c, project, all, plan);
        var questions = included.SelectMany(s => s.Questions).ToList();
        rep.Questions = new QuestionStats
        {
            AfterAnalysis = afterAnalysisQuestions,
            Asked = questions.Count,
            Answered = questions.Count(q => q.Status == "answered"),
            Unknown = unknownAnswers,
            OpenAtEnd = questions.Count(q => q.Status == "open"),
            FactsRevealed = rep.RevealedFacts.Count,
        };

        var proposal = EvalScorer.ProposalMarkdown(project, included);
        await File.WriteAllTextAsync(Path.Combine(caseDir, "proposal.md"), proposal, ct);

        var brief = RfpBrief.FromJson(project.RfpBrief);
        // Case criteria are used when given; ids C1..Cn follow the brief's order, which the outline's coversCriteria hint uses.
        var criteria = c.Criteria.Count > 0
            ? c.Criteria.Select((x, i) => new JudgeCriterion($"C{i + 1}", x.Criterion, x.WeightPct)).ToList()
            : SectionJudge.CriteriaFrom(brief);
        var source = c.Criteria.Count > 0 ? "case" : "rfp-brief";
        if (criteria.Count == 0)
        {
            rep.Warnings.Add("no evaluation criteria in the case or the RFP brief; the judge used one generic criterion");
            criteria = [new JudgeCriterion("C1", "Overall fit to what the client asked for: completeness, concreteness, credibility", null)];
            source = "generic";
        }
        var hintPlan = c.Criteria.Count > 0 && brief?.EvaluationCriteria.Count != c.Criteria.Count ? null : plan;   // hint only when the ids match
        var tender = brief?.Format() ?? string.Join("\n", await db.ProjectFiles.AsNoTracking().Where(f => f.ProjectId == projectId && f.Kind == "rfp").Select(f => f.Text).ToListAsync(ct));
        if (tender.Length > 30_000) tender = tender[..30_000] + "\n[… truncated]";

        rep.Stage = "judging";
        Save(run);
        var v = await scope.ServiceProvider.GetRequiredService<EvalJudge>().JudgeAsync(c, tender, proposal, projectId, ct);
        var revealed = rep.RevealedFacts.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var t in v.Truth) t.Revealed = revealed.Contains(t.Id);
        rep.Truth = new TruthScore
        {
            Facts = v.Truth,
            Expected = v.Truth.Count,
            Covered = v.Truth.Count(t => t.Verdict == "covered"),
            Contradicted = v.Truth.Count(t => t.Verdict == "contradicted"),
            Missing = v.Truth.Count(t => t.Verdict == "missing"),
        };
        rep.Truth.CoveragePct = rep.Truth.Expected == 0 ? 0 : (int)Math.Round(100.0 * rep.Truth.Covered / rep.Truth.Expected);
        rep.Traps = v.Traps;

        var configs = await db.SectionConfigs.AsNoTracking().ToDictionaryAsync(x => x.Key, ct);
        var judgeScopes = new ConcurrentBag<IServiceScope>();
        try
        {
            var score = await SectionJudge.ScoreProposalAsync(() =>
            {
                var js = scopes.CreateScope();
                judgeScopes.Add(js);
                return js.ServiceProvider.GetRequiredService<SectionJudge>();
            }, included, configs, tender, criteria, hintPlan, options.Concurrency, ct);
            rep.Judge = new JudgeScore { ScorePct = score.Overall, Source = source, Criteria = score.PerCriterion, Sections = score.Sections, Summary = v.Summary };
        }
        finally
        {
            foreach (var js in judgeScopes) js.Dispose();
        }
    }

    /// <summary>Re-computes the scores of a finished run from its projects (no new analysis, answers or patches).</summary>
    public (EvalRunReport? Run, string? Error) Rescore(string id)
    {
        if (!_active.IsEmpty) return (null, $"run {_active.Keys.First()} is still running");
        var run = Get(id);
        if (run is null) return (null, $"run {id} not found");
        var cases = Cases(out var errors).ToDictionary(c => c.Id, StringComparer.OrdinalIgnoreCase);
        if (errors.Count > 0) return (null, "invalid case files: " + string.Join("; ", errors));
        var todo = run.Cases.Where(c => c.ProjectId is not null && c.Status == "done").ToList();
        var missing = todo.Where(c => !cases.ContainsKey(c.CaseId)).Select(c => c.CaseId).ToList();
        if (missing.Count > 0) return (null, $"case(s) no longer in {EvalCases.CasesDir(Dir)}: {string.Join(", ", missing)}");
        if (todo.Count == 0) return (null, "the run has no finished case to rescore");
        if (!_active.TryAdd(run.Id, run)) return (null, "a run is already active");
        run.Status = "running";
        _ = Task.Run(async () =>
        {
            var ct = life.ApplicationStopping;
            try
            {
                await Task.WhenAll(todo.Select(async rep =>
                {
                    var callsBefore = rep.Llm.Calls;
                    MeteredLlmClient.Current = rep.Llm;
                    try
                    {
                        // older reports have no list of revealed facts: take them from the per-fact flags
                        if (rep.RevealedFacts.Count == 0 && rep.Truth is { } t) rep.RevealedFacts = t.Facts.Where(f => f.Revealed).Select(f => f.Id).ToList();
                        rep.Warnings.RemoveAll(w => w.StartsWith("rescore", StringComparison.Ordinal));
                        await ScoreCaseAsync(cases[rep.CaseId], rep, run, rep.ProjectId!.Value, rep.Questions?.AfterAnalysis ?? 0, rep.Questions?.Unknown ?? 0, ct);
                        rep.Warnings.Add($"rescored {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC ({rep.Llm.Calls - callsBefore} judge calls, included in llm)");
                    }
                    catch (Exception ex)
                    {
                        log.LogError(ex, "Rescore of {Case} failed", rep.CaseId);
                        rep.Warnings.Add($"rescore failed: {EventWriter.Trim(ex.Message, 200)}");
                    }
                    finally
                    {
                        MeteredLlmClient.Current = null;
                        rep.Stage = null;
                    }
                }));
            }
            finally
            {
                run.Status = run.Cases.All(c => c.Status == "failed") ? "failed" : "done";
                Save(run);
                _active.TryRemove(run.Id, out _);
            }
        });
        return (run, null);
    }

    /// <summary>One section in one round: the expert answers all open questions, the reviewer reviews them, the patch is accepted.</summary>
    private async Task AnswerSectionAsync(EvalCase c, int sectionId, int round, RoundStats stats, ConcurrentBag<QaEntry> qa,
        ConcurrentDictionary<string, bool> revealed, CancellationToken ct)
    {
        List<SimulatedExpert.Answer> answers;
        List<SimulatedExpert.Question> asked;
        string title;
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NoClueDb>();
            var s = await db.Sections.FirstAsync(x => x.Id == sectionId, ct);
            title = s.Title;
            var project = await db.Projects.AsNoTracking().FirstAsync(p => p.Id == s.ProjectId, ct);
            var experts = await db.Experts.AsNoTracking().ToDictionaryAsync(e => e.Id, ct);
            string Who(int? id) => id is { } i && experts.TryGetValue(i, out var e) ? e.Name : project.OwnerName.Length > 0 ? project.OwnerName : "the bid manager";
            var open = s.Questions.Where(q => q.Status == "open").ToList();
            asked = open.Select(q => new SimulatedExpert.Question(q.Id, q.Text, q.ItemKey,
                q.AssigneeExpertId is { } a && experts.TryGetValue(a, out var ex) ? $"{ex.Name}, {ex.RoleTitle}" : Who(null))).ToList();
            answers = await scope.ServiceProvider.GetRequiredService<SimulatedExpert>().AnswerAsync(c, s, asked, s.ProjectId, ct);

            // Recorded exactly like POST /sections/{id}/questions/{qid}/answer (tasks are not maintained in eval projects).
            foreach (var a in answers)
            {
                var q = s.Questions.First(x => x.Id == a.QuestionId);
                q.Status = "answered";
                q.Answer = a.Text;
                q.AnsweredBy = Who(q.AssigneeExpertId);
                q.AnsweredAt = DateTime.UtcNow;
                q.AgentVerdict = AnswerVerdict.Pending;
                q.AgentNote = null;
                q.PatchId = null;
                foreach (var f in a.FactIds) revealed[f] = true;
            }
            s.UpdatedAt = DateTime.UtcNow;
            db.Log(s.ProjectId, s.Id, $"{Author} answered {answers.Count} question(s) in {s.Title} (round {round}, {answers.Count(a => a.Unknown)} unknown)");
            await db.SaveChangesAsync(ct);
        }
        lock (stats)
        {
            stats.Questions += answers.Count;
            stats.AnsweredKnown += answers.Count(a => !a.Unknown);
            stats.AnsweredUnknown += answers.Count(a => a.Unknown);
            stats.ExpertOffTruth += answers.Count(a => a.OffTruth);
        }

        await reviewer.ReviewNowAsync(sectionId);

        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NoClueDb>();
            var s = await db.Sections.FirstAsync(x => x.Id == sectionId, ct);
            var ids = answers.Select(a => a.QuestionId).ToHashSet();
            foreach (var a in answers)
            {
                var q = s.Questions.First(x => x.Id == a.QuestionId);
                var aq = asked.First(x => x.Id == a.QuestionId);
                qa.Add(new QaEntry(round, title, aq.Text, aq.AskedOf, a.Text, a.FactIds, q.AgentVerdict, q.AgentNote));
            }
            var reviewed = s.Questions.Where(q => ids.Contains(q.Id)).ToList();
            var followUps = s.Questions.Count(q => q.FollowUpOf is not null && ids.Contains(q.FollowUpOf) && q.Status == "open");
            lock (stats)
            {
                stats.Used += reviewed.Count(q => q.AgentVerdict == AnswerVerdict.Used);
                stats.Insufficient += reviewed.Count(q => q.AgentVerdict == AnswerVerdict.Insufficient);
                stats.Conflict += reviewed.Count(q => q.AgentVerdict == AnswerVerdict.Conflict);
                stats.FollowUps += followUps;
                if (reviewed.Any(q => q.AgentVerdict == AnswerVerdict.Pending)) stats.ReviewErrors++;
            }

            var patch = await db.SectionPatches.Where(p => p.SectionId == sectionId && p.Status == "proposed" && p.Origin == "answers")
                .OrderByDescending(p => p.Id).FirstOrDefaultAsync(ct);
            if (patch is null) return;
            var ok = Accept(db, s, patch);
            await db.SaveChangesAsync(ct);
            lock (stats) { if (ok) stats.PatchesAccepted++; else stats.PatchesFailed++; }
        }
    }

    /// <summary>Same effect as POST /patches/{id}/accept (SectionEndpoints); false when the section moved on.</summary>
    private static bool Accept(NoClueDb db, Section s, SectionPatch p)
    {
        if (p.BaseVersion != s.Version) return false;
        if (p.NewContent is not null) s.Content = p.NewContent;
        foreach (var u in p.ItemUpdates)
        {
            var item = s.Items.FirstOrDefault(i => i.Key == u.Key);
            if (item is null) continue;
            if (!string.IsNullOrEmpty(u.State)) item.State = u.State;
            if (u.Note is not null) item.Note = u.Note;
            if (u.Sources.Count > 0) item.Sources = u.Sources.Select(x => new SourceRef { Kind = x.Kind, Ref = x.Ref, Quote = x.Quote }).ToList();
            if (item.State == ItemState.Sourced && item.Sources.Count == 0) item.State = ItemState.Drafted;
        }
        s.Version++;
        s.Touch();
        p.Status = "accepted";
        p.DecidedBy = Author;
        p.DecidedAt = DateTime.UtcNow;
        db.Log(s.ProjectId, s.Id, $"{Author} accepted a patch to '{s.Title}': {p.Summary}");
        return true;
    }

    private static async Task<Snapshot> SnapshotAsync(NoClueDb db, int projectId, CancellationToken ct)
    {
        var ctx = await KnowledgeContext.LoadAsync(db, projectId, ct);
        var sections = await db.Sections.AsNoTracking().Where(s => s.ProjectId == projectId && s.Included).OrderBy(s => s.Order).ToListAsync(ct);
        var answers = sections.SelectMany(s => s.Questions).Where(q => q.Status == "answered" && !string.IsNullOrWhiteSpace(q.Answer)).Select(q => q.Answer!);
        return EvalScorer.Snapshot(sections, ctx, answers);
    }

    private static async Task WaitWhileAsync(Func<bool> running, TimeSpan timeout, string what, CancellationToken ct)
    {
        var until = DateTime.UtcNow + timeout;
        while (running())
        {
            if (DateTime.UtcNow > until) throw new TimeoutException($"{what} did not finish within {timeout.TotalMinutes:0} minutes");
            await Task.Delay(TimeSpan.FromSeconds(2), ct);
        }
    }

    private static string QaMarkdown(List<QaEntry> entries)
    {
        var sb = new StringBuilder("# Questions and simulated answers\n");
        foreach (var g in entries.OrderBy(e => e.Round).ThenBy(e => e.Section).GroupBy(e => (e.Round, e.Section)))
        {
            sb.AppendLine($"\n## Round {g.Key.Round} · {g.Key.Section}\n");
            foreach (var e in g)
            {
                sb.AppendLine($"- **Q** ({e.AskedOf}): {e.Question}");
                sb.AppendLine($"  **A**{(e.FactIds.Count > 0 ? $" [{string.Join(", ", e.FactIds)}]" : "")}: {e.Answer}");
                sb.AppendLine($"  → {e.Verdict ?? "?"}{(e.Note is null ? "" : ": " + e.Note)}");
            }
        }
        return sb.ToString();
    }
}
