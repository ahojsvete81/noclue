using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using NoClue.Api.Data;

namespace NoClue.Api.Agents;

/// <summary>
/// Background analysis. Every unit of work gets its own DI scope (and DbContext); nothing is shared across threads
/// except the event writer and the concurrency gate.
/// </summary>
public sealed class AnalysisRunner(IServiceScopeFactory scopes, EventWriter events, LlmOptions options, IHostApplicationLifetime life, IWebHostEnvironment env,
    SectionScorer scorer, ILogger<AnalysisRunner> log)
{
    private readonly ConcurrentDictionary<int, bool> _runningProjects = new();
    private readonly ConcurrentDictionary<int, bool> _runningSections = new();
    private readonly SemaphoreSlim _gate = new(Math.Max(1, options.MaxConcurrency));

    public bool StartProject(int projectId)
    {
        if (!_runningProjects.TryAdd(projectId, true)) return false;
        _ = Task.Run(async () =>
        {
            try { await RunProjectAsync(projectId, life.ApplicationStopping); }
            catch (Exception ex) { log.LogError(ex, "Analysis of project {Id} crashed", projectId); }
            finally { _runningProjects.TryRemove(projectId, out _); }
        });
        return true;
    }

    public bool StartSection(int sectionId)
    {
        if (!_runningSections.TryAdd(sectionId, true)) return false;
        _ = Task.Run(async () =>
        {
            try { await DraftSectionAsync(sectionId, includeExpertInput: true, life.ApplicationStopping); }
            catch (Exception ex) { log.LogError(ex, "Re-draft of section {Id} crashed", sectionId); }
            finally { _runningSections.TryRemove(sectionId, out _); }
        });
        return true;
    }

    public bool IsRunning(int projectId) => _runningProjects.ContainsKey(projectId);

    private async Task RunProjectAsync(int projectId, CancellationToken ct)
    {
        var started = DateTime.UtcNow;
        List<(int Id, string Key, List<string> DependsOn)> plan;
        try
        {
            plan = await PrepareAsync(projectId, ct);
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Analysis preparation failed");
            await FailProjectAsync(projectId, ex.Message);
            return;
        }

        await BuildBriefAsync(projectId, ct);

        // Dependency-aware scheduling: each section waits for its dependencies, then for a free slot.
        var tasks = new Dictionary<string, Task<bool>>();
        var keys = plan.Select(p => p.Key).ToHashSet();
        foreach (var unit in TopoOrder(plan))
        {
            var deps = unit.DependsOn.Where(d => keys.Contains(d) && tasks.ContainsKey(d)).Select(d => tasks[d]).ToList();
            tasks[unit.Key] = Task.Run(async () =>
            {
                await Task.WhenAll(deps);
                await _gate.WaitAsync(ct);
                try { return await DraftSectionAsync(unit.Id, includeExpertInput: false, ct); }
                finally { _gate.Release(); }
            }, ct);
        }
        var results = await Task.WhenAll(tasks.Values);

        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NoClueDb>();
        var project = await db.Projects.FirstAsync(p => p.Id == projectId, ct);
        var sections = await db.Sections.AsNoTracking().Where(s => s.ProjectId == projectId && s.Included).ToListAsync(ct);
        var taskCount = await db.Tasks.CountAsync(t => t.ProjectId == projectId, ct);
        if (results.Length > 0 && results.All(ok => !ok))
        {
            project.Status = ProjectStatus.Failed;
            project.Error = "All sections failed to draft. See the events for details.";
        }
        else
        {
            project.Status = ProjectStatus.Analyzed;
            project.Error = results.Any(ok => !ok) ? $"{results.Count(ok => !ok)} section(s) failed" : null;
            project.AnalyzedAt = DateTime.UtcNow;
        }
        await db.SaveChangesAsync(ct);
        var avg = sections.Count == 0 ? 0 : (int)Math.Round(sections.Average(s => s.ReadinessPct));
        await events.WriteAsync(projectId, null, project.Status == ProjectStatus.Failed ? "error" : "result",
            $"Analysis {(project.Status == ProjectStatus.Failed ? "failed" : "finished")} · average readiness {avg} % · {taskCount} tasks · {(DateTime.UtcNow - started).TotalSeconds:0} s");

        // AI score once per drafted section (workspace W5); the project is already analyzed, IsRunning stays true until done
        if (project.Status != ProjectStatus.Failed && scorer.AfterAnalysis)
        {
            try { await scorer.ScoreProjectAsync(projectId, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "AI scores after the analysis of project {Id} failed", projectId);
                await events.WriteAsync(projectId, null, "error", $"AI score after the analysis failed: {EventWriter.Trim(ex.Message, 300)}");
            }
        }
    }

    /// <summary>
    /// Reads the whole RFP once into a structured brief that every section drafter gets. Skipped when the stored brief
    /// is newer than the newest RFP file. Failure is not fatal.
    /// </summary>
    public async Task BuildBriefAsync(int projectId, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NoClueDb>();
        var project = await db.Projects.FirstAsync(p => p.Id == projectId, ct);
        var newestRfp = await db.ProjectFiles.Where(f => f.ProjectId == projectId && f.Kind == "rfp").MaxAsync(f => (DateTime?)f.CreatedAt, ct);
        var rfpCount = await db.ProjectFiles.CountAsync(f => f.ProjectId == projectId && f.Kind == "rfp", ct);
        if (project.RfpBrief is not null && project.RfpBriefAt is { } at && newestRfp is { } nr && at > nr && BriefFileCount(project) == rfpCount
            && RfpBrief.FromJson(project.RfpBrief)?.Version == RfpBrief.CurrentVersion)
        {
            await events.WriteAsync(projectId, null, "info", "RFP brief is up to date; reused");
            return;
        }
        project.RfpBrief = null;
        project.RfpBriefAt = null;
        await db.SaveChangesAsync(ct);
        try
        {
            var ctx = await KnowledgeContext.LoadAsync(db, projectId, ct);
            if (ctx.RfpFiles.Count == 0) return;
            await events.WriteAsync(projectId, null, "info", "Reading the whole RFP into a brief (requirements, evaluation criteria, deadlines, rules)");
            var brief = await scope.ServiceProvider.GetRequiredService<RfpBriefer>().BriefAsync(ctx, ct);
            if (brief is null)
            {
                await events.WriteAsync(projectId, null, "error", "RFP brief was not produced; sections are drafted from the RFP text only");
                return;
            }
            brief.FileCount = ctx.RfpFiles.Count;
            project.RfpBrief = brief.ToJson();
            project.RfpBriefAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            var must = brief.Requirements.Count(r => r.Priority == "MUST");
            await events.WriteAsync(projectId, null, "result",
                $"RFP brief · {brief.Requirements.Count} requirements ({must} MUST) · {brief.Issues.Count} issues / risks · {brief.EvaluationCriteria.Count} evaluation criteria · " +
                $"{brief.Deadlines.Count} dates · {brief.Ambiguities.Count} ambiguities");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "RFP brief of project {Id} failed", projectId);
            await events.WriteAsync(projectId, null, "error", $"RFP brief failed: {EventWriter.Trim(ex.Message, 300)}");
        }
    }

    private static int BriefFileCount(Project p) => RfpBrief.FromJson(p.RfpBrief)?.FileCount ?? -1;

    /// <summary>Sets the project analyzing, resets sections and tasks, assigns owners. Returns the drafting plan.</summary>
    private async Task<List<(int Id, string Key, List<string> DependsOn)>> PrepareAsync(int projectId, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NoClueDb>();
        var project = await db.Projects.FirstAsync(p => p.Id == projectId, ct);
        project.Status = ProjectStatus.Analyzing;
        project.Error = null;
        await db.SaveChangesAsync(ct);
        await events.WriteAsync(projectId, null, "info", $"Analysis started · model {options.Model}");

        var configs = await db.SectionConfigs.AsNoTracking().OrderBy(c => c.Order).ToListAsync(ct);
        // Types added to the library later get a section that is not included; the outline decides.
        var all = await Outline.EnsureTypesAsync(db, projectId, ct);
        Outline.Renumber(all);
        // Only the sections of the outline are reset and drafted; excluded ones keep their work.
        var sections = all.Where(s => s.Included).ToList();

        var kctx = await KnowledgeContext.LoadAsync(db, projectId, ct);
        var experts = kctx.Experts;
        var routing = RoutingContext.From(kctx);
        // Owners are assigned in section order so the per-project load counts.
        foreach (var s in sections.OrderBy(x => x.Order))
        {
            var c = configs.FirstOrDefault(x => x.Key == s.ConfigKey);
            if (c is null) continue;
            s.Items = Outline.EffectiveChecklist(c, s).Select(i => new SectionItem { Key = i.Key, Text = i.Text, Weight = i.Weight }).ToList();
            var hadContent = s.Content.Length > 0;
            s.Content = "";
            s.Questions = [];
            s.Status = SectionStatus.Pending;
            s.ReadinessPct = 0;
            s.AgentState = AgentStates.Queued;
            s.AgentNote = "Waiting to be drafted";
            s.AgentUpdatedAt = DateTime.UtcNow;
            s.Version++;
            s.UpdatedAt = DateTime.UtcNow;
            if (hadContent) SectionHistory.Record(db, s, ActorKind.Ai, SectionHistory.AiActor, RevisionOrigin.Draft, "cleared for a new analysis");
            var m = ExpertMatcher.Route(OwnerRule(c, Playbooks.Get(env.ContentRootPath, c.Key)), routing, useLoad: true);
            s.OwnerExpertId = m.Owner?.Id;
            s.OwnerReason = m.Reason;
            s.BackupExpertIds = m.Backups.Select(b => b.Id).ToList();
            if (m.Owner is not null) routing.Load[m.Owner.Id] = routing.Load.GetValueOrDefault(m.Owner.Id) + 1;
        }
        await db.Tasks.Where(t => t.ProjectId == projectId).ExecuteDeleteAsync(ct);
        await db.SaveChangesAsync(ct);

        var withOwner = sections.Count(s => s.OwnerExpertId is not null);
        await events.WriteAsync(projectId, null, "info", $"Sections reset · owners assigned to {withOwner}/{sections.Count} sections");
        foreach (var s in sections.OrderBy(x => x.Order))
        {
            var owner = experts.FirstOrDefault(e => e.Id == s.OwnerExpertId);
            await events.WriteAsync(projectId, s.Id, "info", owner is null ? $"{s.Title} → {s.OwnerReason}" : $"{s.Title} → {owner.Name} ({s.OwnerReason})");
        }

        // Unit keys are the type keys; custom sections (several per project, never a dependency) get their own key.
        return sections.Where(s => configs.Any(c => c.Key == s.ConfigKey)).OrderBy(s => s.Order)
            .Select(s => (s.Id, UnitKey(s), ReadsFrom(configs.First(c => c.Key == s.ConfigKey), Playbooks.Get(env.ContentRootPath, s.ConfigKey)))).ToList();
    }

    private static string UnitKey(Section s) => s.ConfigKey == Outline.CustomKey ? $"{Outline.CustomKey}#{s.Id}" : s.ConfigKey;

    /// <summary>Owner rule of the playbook, or the config's owner role / required skills when there is none.</summary>
    public static RoutingRule OwnerRule(SectionConfig c, Playbook? pb)
        => pb is not null && (pb.Owner.Roles.Count > 0 || pb.Owner.FallbackRoles.Count > 0 || pb.Owner.Skills.Count > 0) ? pb.Owner : ExpertMatcher.DefaultRule(c);

    /// <summary>Sections drafted before this one: config dependsOn plus the playbook's inputs.sections.</summary>
    private static List<string> ReadsFrom(SectionConfig c, Playbook? pb)
        => c.DependsOn.Concat(pb?.Inputs.Sections ?? []).Where(k => k != c.Key).Distinct().ToList();

    private static IEnumerable<(int Id, string Key, List<string> DependsOn)> TopoOrder(List<(int Id, string Key, List<string> DependsOn)> plan)
    {
        var done = new HashSet<string>();
        var byKey = plan.ToDictionary(p => p.Key);
        var result = new List<(int, string, List<string>)>();
        void Visit(string key, HashSet<string> path)
        {
            if (done.Contains(key) || !byKey.TryGetValue(key, out var u) || !path.Add(key)) return;  // path guards cycles
            foreach (var d in u.DependsOn) Visit(d, path);
            path.Remove(key);
            if (done.Add(key)) result.Add(u);
        }
        foreach (var p in plan) Visit(p.Key, []);
        return result;
    }

    /// <summary>Drafts one section in its own scope. Returns false when the section failed.</summary>
    public async Task<bool> DraftSectionAsync(int sectionId, bool includeExpertInput, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NoClueDb>();
        var drafter = scope.ServiceProvider.GetRequiredService<SectionDrafter>();
        var section = await db.Sections.FirstAsync(s => s.Id == sectionId, ct);
        var projectId = section.ProjectId;
        try
        {
            // The type's checklist plus the items this client asks for in this section (outline, OUT-05).
            var config = Outline.WithChecklist(await db.SectionConfigs.AsNoTracking().FirstAsync(c => c.Key == section.ConfigKey, ct), section);
            var ctx = await KnowledgeContext.LoadAsync(db, projectId, ct);
            // Only the sections of the outline count: owners, dependencies and the outline context for the drafter.
            var allSections = await db.Sections.AsNoTracking().Where(s => s.ProjectId == projectId && s.Included).OrderBy(s => s.Order).ToListAsync(ct);
            var typeTitles = await db.SectionConfigs.AsNoTracking().ToDictionaryAsync(c => c.Key, c => c.Title, ct);

            var playbook = Playbooks.Get(env.ContentRootPath, config.Key);
            var routing = RoutingContext.From(ctx);
            if (includeExpertInput && section.OwnerExpertId is null)
            {
                // single re-draft on a project that was never analysed: assign the owner now (load from the other sections)
                foreach (var o in allSections.Where(x => x.Id != section.Id && x.OwnerExpertId is not null))
                    routing.Load[o.OwnerExpertId!.Value] = routing.Load.GetValueOrDefault(o.OwnerExpertId!.Value) + 1;
                var m = ExpertMatcher.Route(OwnerRule(config, playbook), routing, useLoad: true);
                section.OwnerExpertId = m.Owner?.Id;
                section.OwnerReason = m.Reason;
                section.BackupExpertIds = m.Backups.Select(b => b.Id).ToList();
            }
            if (section.Items.Count == 0)
                section.Items = config.Checklist.Select(i => new SectionItem { Key = i.Key, Text = i.Text, Weight = i.Weight }).ToList();
            else if (includeExpertInput)
                Outline.SyncItems(section, config.Checklist);   // client items added or removed since the last draft
            var before = section.Items.Select(i => new SectionItem { Key = i.Key, Text = i.Text, Weight = i.Weight, State = i.State, Note = i.Note, Sources = i.Sources.ToList() }).ToList();

            section.Status = SectionStatus.Drafting;
            section.UpdatedAt = DateTime.UtcNow;
            section.AgentState = AgentStates.Working;
            section.AgentNote = includeExpertInput ? "Re-drafting the section with the new materials and answers" : "Drafting the section";
            section.AgentUpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            await events.WriteAsync(projectId, sectionId, "info", $"{section.Title} · drafting");

            var owner = ctx.Experts.FirstOrDefault(e => e.Id == section.OwnerExpertId);
            var input = new SectionDrafter.DraftInput
            {
                Section = section, Config = config, Ctx = ctx, Db = db, Owner = owner,
                Backups = section.BackupExpertIds.Select(id => ctx.Experts.FirstOrDefault(e => e.Id == id)).OfType<Expert>().ToList(),
                AllOwners = allSections.Select(s => (s.Title, ctx.Experts.FirstOrDefault(e => e.Id == s.OwnerExpertId))).ToList(),
                Dependencies = ReadsFrom(config, playbook)
                    .Select(k => allSections.FirstOrDefault(s => s.ConfigKey == k)).OfType<Section>()
                    .Select(s => (s.ConfigKey, s.Title, s.Content)).ToList(),
                MissingDependencies = ReadsFrom(config, playbook)
                    .Where(k => allSections.All(s => s.ConfigKey != k))
                    .Select(k => typeTitles.GetValueOrDefault(k, k)).ToList(),
                OutlineParts = allSections.Where(s => s.Id != section.Id)
                    .Select(s => (s.Number, s.Title, typeTitles.GetValueOrDefault(s.ConfigKey, s.ConfigKey), s.Instructions)).ToList(),
                IncludeExpertInput = includeExpertInput,
                Playbook = playbook,
                OwnsComplianceMatrix = OwnsComplianceMatrix(section, allSections),
            };
            var draft = await drafter.DraftAsync(input, ct);

            // Expert work is never lost on a re-draft: approved items and expert-sourced items stay unless the new one is as good.
            if (includeExpertInput)
                for (var i = 0; i < draft.Items.Count; i++)
                {
                    var old = before.FirstOrDefault(b => b.Key == draft.Items[i].Key);
                    if (old is null) continue;
                    if (old.State == ItemState.Approved || (old.State == ItemState.Sourced && draft.Items[i].State != ItemState.Sourced))
                        draft.Items[i] = old;
                }
            var answered = includeExpertInput ? section.Questions.Where(q => q.Status == "answered").ToList() : [];

            var draftReason = includeExpertInput ? "re-draft with the new materials and answers"
                : await db.SectionRevisions.AnyAsync(r => r.SectionId == sectionId && r.Content != "", ct) ? "re-draft (new analysis)" : "first draft";
            section.Items = draft.Items;
            section.Content = draft.Content;
            section.Questions = [.. answered, .. draft.Questions.Where(q => q.ItemKey is null || draft.Items.First(i => i.Key == q.ItemKey).State != ItemState.Approved)];
            var fallbackOwner = owner ?? ctx.Experts.FirstOrDefault(e => e.Name.Equals(ctx.Project.OwnerName, StringComparison.OrdinalIgnoreCase));
            var contributors = RouteContributors(playbook, routing);
            RouteQuestions(section, contributors, fallbackOwner);
            section.Status = SectionStatus.NeedsExpert;   // Apply sets needs_expert / ready_for_review
            section.Version++;
            section.UpdatedAt = DateTime.UtcNow;
            SectionHistory.Record(db, section, ActorKind.Ai, SectionHistory.AiActor, RevisionOrigin.Draft, draftReason);
            Readiness.Apply(section);
            section.AgentState = AgentStates.Idle;
            section.AgentNote = $"Drafted · {section.ReadinessPct} % ready · {section.Questions.Count(q => q.Status == "open")} open questions" +
                                (draft.Coverage is { OwnsMatrix: true } cov ? $" · {cov.Short}" : "");
            section.AgentUpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);

            var openQ = section.Questions.Count(q => q.Status == "open");
            if (draft.Downgrades.Count > 0)
                await events.WriteAsync(projectId, sectionId, "info", $"{section.Title} · grounding audit: {draft.Downgrades.Count} issue(s) downgraded — {EventWriter.Trim(string.Join("; ", draft.Downgrades), 300)}");
            if (draft.Coverage is { } coverage)
                await events.WriteAsync(projectId, sectionId, "result", $"{section.Title} · {coverage.Describe()}");
            var split = section.Questions.Where(q => q.Status == "open").GroupBy(q => q.AssigneeExpertId)
                .Select(g => (Name: ctx.Experts.FirstOrDefault(e => e.Id == g.Key)?.Name ?? "project owner", Count: g.Count(), IsOwner: g.Key == owner?.Id))
                .OrderByDescending(x => x.IsOwner).ToList();
            var to = split.Count switch
            {
                0 => owner?.Name ?? "project owner",
                1 => split[0].Name,
                _ => string.Join(", ", split.Select(x => $"{x.Name} ({x.Count})")),
            };
            await events.WriteAsync(projectId, sectionId, "result",
                $"{section.Title} · {section.ReadinessPct} % ready · {openQ} question{(openQ == 1 ? "" : "s")} → {to}");

            await events.WriteAsync(projectId, sectionId, "info", RoutingSummary(section, playbook, owner, contributors, ctx.Experts));
            await UpsertTasksAsync(db, section, fallbackOwner, ct);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            log.LogError(ex, "Drafting section {Id} failed", sectionId);
            db.ChangeTracker.Clear();
            var s = await db.Sections.FirstAsync(x => x.Id == sectionId, CancellationToken.None);
            s.Status = SectionStatus.Failed;
            s.UpdatedAt = DateTime.UtcNow;
            s.AgentState = AgentStates.Idle;
            s.AgentNote = "Drafting failed";
            s.AgentUpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(CancellationToken.None);
            await events.WriteAsync(projectId, sectionId, "error", $"{s.Title} · drafting failed: {EventWriter.Trim(ex.Message, 300)}");
            return false;
        }
    }

    /// <summary>
    /// The section that must answer every requirement of the brief (DR-02): the requirements response, or the solution when
    /// the outline has no requirements response. A part presented as slides never holds the matrix.
    /// </summary>
    public static bool OwnsComplianceMatrix(Section section, IEnumerable<Section> outline)
        => section.OutputForm != OutputForm.Slides
           && (section.ConfigKey == "requirements-response"
               || (section.ConfigKey == "solution" && outline.All(s => s.ConfigKey != "requirements-response" || s.OutputForm == OutputForm.Slides)));

    private static List<(ContributorRule Rule, ExpertMatch Match)> RouteContributors(Playbook? pb, RoutingContext routing)
        => pb?.Contributors.Select(r => (r, ExpertMatcher.Route(r, routing, useLoad: false))).ToList() ?? [];

    /// <summary>Open questions on a contributor's items go to that contributor, all others to the section owner.</summary>
    private static void RouteQuestions(Section section, List<(ContributorRule Rule, ExpertMatch Match)> contributors, Expert? owner)
    {
        foreach (var q in section.Questions.Where(q => q.Status == "open"))
        {
            var c = contributors.FirstOrDefault(x => x.Match.Owner is not null && q.ItemKey is not null
                && x.Rule.Items.Contains(q.ItemKey, StringComparer.OrdinalIgnoreCase));
            if (c.Match?.Owner is { } who)
            {
                q.AssigneeExpertId = who.Id;
                q.AssigneeReason = string.IsNullOrWhiteSpace(c.Rule.Why) ? c.Match.Reason : $"{c.Match.Reason} · {c.Rule.Why}";
            }
            else
            {
                q.AssigneeExpertId = owner?.Id;
                q.AssigneeReason = owner is null ? ExpertMatcher.NoExpertReason
                    : section.OwnerExpertId == owner.Id ? $"Section owner · {section.OwnerReason}" : "Project owner (no section owner)";
            }
        }
    }

    private static string RoutingSummary(Section s, Playbook? pb, Expert? owner, List<(ContributorRule Rule, ExpertMatch Match)> contributors, List<Expert> experts)
    {
        var parts = new List<string> { s.Title, pb is null ? "no playbook (default routing)" : $"playbook {pb.Key} v{pb.Version}", $"owner {owner?.Name ?? "none"}" };
        foreach (var g in s.Questions.Where(q => q.Status == "open" && q.AssigneeExpertId is not null && q.AssigneeExpertId != s.OwnerExpertId).GroupBy(q => q.AssigneeExpertId))
        {
            var name = experts.FirstOrDefault(e => e.Id == g.Key)?.Name ?? $"expert {g.Key}";
            var items = string.Join(", ", g.Select(q => q.ItemKey).Distinct());
            parts.Add($"{items} → {name} ({g.Count()} question{(g.Count() == 1 ? "" : "s")})");
        }
        var unused = contributors.Where(c => c.Match.Owner is null).SelectMany(c => c.Rule.Items).ToList();
        if (unused.Count > 0) parts.Add($"no contributor found for {string.Join(", ", unused)}");
        return string.Join(" · ", parts);
    }

    /// <summary>
    /// Tasks per section and per person: the owner gets "Complete &lt;section&gt;" while missing/drafted items or owner
    /// questions remain; each contributor gets "Answer N questions in &lt;section&gt;". Earlier open tasks are replaced.
    /// </summary>
    private async Task UpsertTasksAsync(NoClueDb db, Section section, Expert? owner, CancellationToken ct)
    {
        await db.Tasks.Where(t => t.SectionId == section.Id && t.Status == "open").ExecuteDeleteAsync(ct);
        var open = section.Questions.Where(q => q.Status == "open").ToList();
        var missing = section.Items.Where(i => i.State == ItemState.Missing).ToList();
        var drafted = section.Items.Where(i => i.State == ItemState.Drafted).ToList();
        var due = RoutingContext.DueDateFor(await db.Projects.AsNoTracking().FirstAsync(p => p.Id == section.ProjectId, ct));

        var ownerQs = open.Where(q => q.AssigneeExpertId is null || q.AssigneeExpertId == owner?.Id).ToList();
        if (owner is not null && (missing.Count > 0 || drafted.Count > 0 || ownerQs.Count > 0))
        {
            var desc = new List<string>();
            if (ownerQs.Count > 0) { desc.Add("Questions:"); desc.AddRange(ownerQs.Select(q => $"- {q.Text}")); }
            var missingNoQ = missing.Where(m => open.All(q => q.ItemKey != m.Key)).ToList();
            if (missingNoQ.Count > 0) { desc.Add("Missing:"); desc.AddRange(missingNoQ.Select(m => $"- {m.Text}")); }
            if (drafted.Count > 0) { desc.Add("Check drafted items:"); desc.AddRange(drafted.Select(m => $"- {m.Text}{(m.Note is null ? "" : $" ({m.Note})")}")); }
            db.Tasks.Add(new TaskItem
            {
                ProjectId = section.ProjectId, SectionId = section.Id, ExpertId = owner.Id,
                Title = $"Complete {section.Title}", Description = string.Join("\n", desc), DueDate = due,
            });
        }
        else if (owner is null && (missing.Count > 0 || ownerQs.Count > 0))
            await events.WriteAsync(section.ProjectId, section.Id, "info", $"{section.Title} · no expert to assign the task to");

        foreach (var g in open.Where(q => q.AssigneeExpertId is not null && q.AssigneeExpertId != owner?.Id).GroupBy(q => q.AssigneeExpertId!.Value))
        {
            var n = g.Count();
            db.Tasks.Add(new TaskItem
            {
                ProjectId = section.ProjectId, SectionId = section.Id, ExpertId = g.Key,
                Title = $"Answer {n} question{(n == 1 ? "" : "s")} in {section.Title}",
                Description = string.Join("\n", g.Select(q => $"- {q.Text}" + (q.AssigneeReason is null ? "" : $"\n  (why you: {q.AssigneeReason})"))),
                DueDate = due,
            });
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task FailProjectAsync(int projectId, string error)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NoClueDb>();
        var p = await db.Projects.FirstOrDefaultAsync(x => x.Id == projectId);
        if (p is null) return;
        p.Status = ProjectStatus.Failed;
        p.Error = EventWriter.Trim(error, 900);
        await db.SaveChangesAsync();
        await events.WriteAsync(projectId, null, "error", $"Analysis failed: {EventWriter.Trim(error, 300)}");
    }
}
