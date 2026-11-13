using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using NoClue.Api.Data;

namespace NoClue.Api.Agents;

/// <summary>
/// Proposes the outline of a proposal in the background (RFP brief → outline planner) and applies it to the project's
/// sections: included / excluded, order, client-facing titles, instructions. Excluded sections keep their work.
/// </summary>
public sealed class OutlineService(IServiceScopeFactory scopes, EventWriter events, AnalysisRunner runner, IHostApplicationLifetime life, ILogger<OutlineService> log)
{
    private readonly ConcurrentDictionary<int, bool> _running = new();
    private readonly ConcurrentDictionary<int, string> _previous = new();   // outline status before planning, restored on failure

    public bool IsRunning(int projectId) => _running.ContainsKey(projectId);

    /// <summary>Most saved templates offered to the agent next to the built-in ones (newest first).</summary>
    private const int MaxSavedTemplates = 8;

    public bool Start(int projectId, string? instructions, string? author)
    {
        if (runner.IsRunning(projectId) || !_running.TryAdd(projectId, true)) return false;
        _ = Task.Run(async () =>
        {
            try { await ProposeAsync(projectId, instructions, author, life.ApplicationStopping); }
            catch (Exception ex)
            {
                log.LogError(ex, "Outline of project {Id} failed", projectId);
                await events.WriteAsync(projectId, null, "error", $"Outline proposal failed: {EventWriter.Trim(ex.Message, 300)}");
                await SetStatusAsync(projectId, fallback: true);
            }
            finally { _running.TryRemove(projectId, out _); }
        });
        return true;
    }

    private async Task ProposeAsync(int projectId, string? instructions, string? author, CancellationToken ct)
    {
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NoClueDb>();
            var project = await db.Projects.FirstAsync(p => p.Id == projectId, ct);
            _previous[projectId] = project.OutlineStatus == OutlineStatus.Planning ? OutlineStatus.None : project.OutlineStatus;
            project.OutlineStatus = OutlineStatus.Planning;
            project.OutlineInstructions = string.IsNullOrWhiteSpace(instructions) ? null : instructions.Trim();
            await db.SaveChangesAsync(ct);
        }
        await events.WriteAsync(projectId, null, "info",
            $"{Core(author)} asked for an outline proposal" + (string.IsNullOrWhiteSpace(instructions) ? "" : $" · instructions: {EventWriter.Trim(instructions!, 200)}"));

        await runner.BuildBriefAsync(projectId, ct);

        using var s2 = scopes.CreateScope();
        var db2 = s2.ServiceProvider.GetRequiredService<NoClueDb>();
        var ctx = await KnowledgeContext.LoadAsync(db2, projectId, ct);
        var brief = RfpBrief.FromJson(ctx.Project.RfpBrief);
        var library = await db2.SectionConfigs.AsNoTracking().OrderBy(c => c.Order).ToListAsync(ct);
        var current = await Outline.EnsureTypesAsync(db2, projectId, ct);
        await db2.SaveChangesAsync(ct);
        // Template layer: the bid manager's chosen template, otherwise all built-in ones and the newest saved ones.
        var allTemplates = await Templates.ListAsync(db2, ct);
        var chosen = ctx.Project.TemplateKey is { } tk ? allTemplates.FirstOrDefault(t => t.Key == tk) : null;
        var offered = allTemplates.Where(t => t.BuiltIn).Concat(allTemplates.Where(t => !t.BuiltIn).Take(MaxSavedTemplates)).ToList();
        var previousTemplate = OutlinePlan.FromJson(ctx.Project.OutlinePlan)?.TemplateKey;

        if (ctx.RfpFiles.Count == 0)
        {
            await events.WriteAsync(projectId, null, "error", "No RFP uploaded: the outline stays the generic default. Upload the RFP and propose again.");
            await SetStatusAsync(projectId, fallback: true);
            return;
        }
        await events.WriteAsync(projectId, null, "info", "Proposing the outline from what the RFP asks for");
        var plan = await s2.ServiceProvider.GetRequiredService<OutlinePlanner>().PlanAsync(ctx, brief, library, current, instructions, offered, chosen, previousTemplate, ct);
        if (plan is null)
        {
            await events.WriteAsync(projectId, null, "error", "The outline agent did not return an outline; the current outline is kept");
            await SetStatusAsync(projectId, fallback: true);
            return;
        }

        var project2 = await db2.Projects.FirstAsync(p => p.Id == projectId, ct);
        Apply(db2, project2, current, library, plan);
        await db2.SaveChangesAsync(ct);
        // custom sections created by the plan get ids only now
        foreach (var ps in plan.Sections.Where(x => x.SectionId is null))
            ps.SectionId = current.FirstOrDefault(x => x.ConfigKey == Outline.CustomKey && x.Included && x.Title == ps.Title)?.Id;
        foreach (var rp in plan.RequestedParts) rp.SectionId = rp.SectionIndex >= 0 && rp.SectionIndex < plan.Sections.Count ? plan.Sections[rp.SectionIndex].SectionId : null;
        project2.OutlinePlan = plan.ToJson();
        // The tender type is what the agent read from the RFP; a forced template of another type does not change it.
        project2.TenderType = plan.TenderType is null or TenderType.Other ? chosen?.TenderType ?? plan.TenderType : plan.TenderType;
        await db2.SaveChangesAsync(ct);

        var uncovered = plan.RequestedParts.Count(r => r.SectionIndex < 0);
        await events.WriteAsync(projectId, null, "result",
            $"Outline proposed · {plan.Sections.Count} parts · {plan.RequestedParts.Count} items the RFP asks for" +
            $" · {TenderType.Label(plan.TenderType)}, " + (plan.TemplateTitle is { } tt ? $"template '{tt}' ({plan.TemplateChosenBy})" : "generic default") +
            (uncovered > 0 ? $" ({uncovered} not covered)" : "") + (plan.Notes.Length > 0 ? $" · {EventWriter.Trim(plan.Notes, 300)}" : ""));
    }

    /// <summary>Applies a plan to the sections (does not save). Sections the plan leaves out are excluded, never deleted when they hold work.</summary>
    private static void Apply(NoClueDb db, Project project, List<Section> sections, List<SectionConfig> library, OutlinePlan plan)
    {
        var used = new HashSet<Section>();
        // A person's decisions win over the agent: sections a person excluded stay excluded, parts a person added stay.
        var keptOut = sections.Where(x => x.Origin == SectionOrigin.User && !x.Included).ToHashSet();
        var skipped = new HashSet<int>();
        for (var i = 0; i < plan.Sections.Count; i++)
        {
            var ps = plan.Sections[i];
            var cfg = library.First(c => c.Key == ps.Type);
            Section? s = ps.Type == Outline.CustomKey
                ? sections.FirstOrDefault(x => x.ConfigKey == Outline.CustomKey && !used.Contains(x) && x.Title.Equals(ps.Title, StringComparison.OrdinalIgnoreCase))
                : sections.FirstOrDefault(x => x.ConfigKey == ps.Type);
            if (s is not null && keptOut.Contains(s))
            {
                used.Add(s);
                skipped.Add(i);
                ps.SectionId = null;
                continue;
            }
            if (s is null)
            {
                s = Outline.NewSection(cfg, project.Id, included: true, SectionOrigin.Rfp);
                db.Sections.Add(s);
                sections.Add(s);
            }
            used.Add(s);
            var userEdited = s.Origin == SectionOrigin.User;
            s.Included = true;
            s.Order = i;
            s.Title = userEdited && s.Title.Length > 0 ? s.Title : ps.Title;
            s.OutlineReason = ps.Reason;
            s.RfpRef = ps.RfpRef;
            if (!userEdited || string.IsNullOrWhiteSpace(s.Instructions)) s.Instructions = ps.Instructions;
            // Client-specific checklist items: the plan's, unless a person already edited them.
            if (!userEdited || s.ExtraChecklist.Count == 0)
                s.ExtraChecklist = Outline.MergeItems(s.ExtraChecklist, ps.Checklist.Select(x => (x.Text, x.Weight)), Outline.RfpItemPrefix);
            // Items follow at once (states of existing keys kept), so readiness shows what this client still misses.
            Outline.SyncItems(s, Outline.EffectiveChecklist(cfg, s));
            if (s.Status is not (SectionStatus.Pending or SectionStatus.Drafting)) Readiness.Apply(s);
            if (!userEdited) { s.Origin = SectionOrigin.Rfp; s.OutputForm = ps.Form; s.BudgetPages = ps.Pages; s.BudgetMinutes = ps.Minutes; }
            ps.SectionId = s.Id == 0 ? null : s.Id;
        }
        foreach (var rp in plan.RequestedParts.Where(r => skipped.Contains(r.SectionIndex)))
        {
            rp.SectionIndex = -1;
            rp.Note = "the bid manager excluded the part that would cover it";
        }
        var nextOrder = plan.Sections.Count;
        foreach (var s in sections.Where(x => !used.Contains(x)).OrderBy(x => library.FindIndex(c => c.Key == x.ConfigKey)).ToList())
        {
            if (s.Origin == SectionOrigin.User && s.Included)
            {
                s.Order = nextOrder++;   // a part a person added stays in the outline
                continue;
            }
            if (s.ConfigKey == Outline.CustomKey && s.Content.Length == 0 && s.Questions.Count == 0 && s.Id != 0)
            {
                db.Sections.Remove(s);
                sections.Remove(s);
                continue;
            }
            s.Included = false;
            s.Order = 100 + nextOrder++;
        }
        Outline.Renumber(sections);
        if (plan.PageLimit is { } limit) project.PageLimit = limit;
        project.OutlineStatus = OutlineStatus.Proposed;
    }

    /// <summary>
    /// A person's outline edit: the list is the new order; rows without id create custom sections; standard sections
    /// missing from the list are excluded, custom ones deleted when empty. Does not save.
    /// </summary>
    public static async Task<string?> ApplyEditAsync(NoClueDb db, Project project, OutlineEditRequest req)
    {
        var library = await db.SectionConfigs.AsNoTracking().OrderBy(c => c.Order).ToListAsync();
        var sections = await Outline.EnsureTypesAsync(db, project.Id);
        var rows = req.Sections ?? [];
        var seen = new HashSet<Section>();
        for (var i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            Section? s;
            if (r.Id is { } id)
            {
                s = sections.FirstOrDefault(x => x.Id == id);
                if (s is null) return $"section {id} is not part of this project";
            }
            else
            {
                var key = string.IsNullOrWhiteSpace(r.ConfigKey) ? Outline.CustomKey : r.ConfigKey.Trim();
                var cfg = library.FirstOrDefault(c => c.Key == key);
                if (cfg is null) return $"unknown section type '{key}'";
                s = key == Outline.CustomKey ? null : sections.FirstOrDefault(x => x.ConfigKey == key);
                if (s is null)
                {
                    s = Outline.NewSection(cfg, project.Id, included: true, SectionOrigin.User);
                    db.Sections.Add(s);
                    sections.Add(s);
                }
            }
            if (!seen.Add(s)) return $"section '{s.Title}' is listed twice";
            var changed = (r.Title is not null && r.Title.Trim() != s.Title) || (r.Instructions ?? "") != (s.Instructions ?? "") || (r.Included ?? true) != s.Included;
            if (!string.IsNullOrWhiteSpace(r.Title)) s.Title = r.Title.Trim();
            s.Instructions = string.IsNullOrWhiteSpace(r.Instructions) ? null : r.Instructions.Trim();
            s.Included = r.Included ?? true;
            s.Order = i;
            if (r.Checklist is not null && SetChecklist(s, r.Checklist, library.First(c => c.Key == s.ConfigKey))) changed = true;
            if (r.OutputForm is not null && OutputForm.Normalize(r.OutputForm) != s.OutputForm) { s.OutputForm = OutputForm.Normalize(r.OutputForm); changed = true; }
            // budgets: null = unchanged, 0 = none
            if (r.BudgetPages is { } bp && (bp > 0 ? bp : (int?)null) != s.BudgetPages) { s.BudgetPages = bp > 0 ? bp : null; changed = true; }
            if (r.BudgetMinutes is { } bm && (bm > 0 ? bm : (int?)null) != s.BudgetMinutes) { s.BudgetMinutes = bm > 0 ? bm : null; changed = true; }
            if (changed || r.Id is null) s.Origin = SectionOrigin.User;
            if (s.ConfigKey == Outline.CustomKey && s.Included && string.IsNullOrWhiteSpace(s.Instructions))
                return $"custom part '{s.Title}' needs instructions saying what it must contain";
        }
        var next = rows.Count;
        foreach (var s in sections.Where(x => !seen.Contains(x)).ToList())
        {
            if (s.ConfigKey == Outline.CustomKey && s.Content.Length == 0 && s.Questions.Count == 0)
            {
                if (s.Id != 0) db.Sections.Remove(s);
                sections.Remove(s);
                continue;
            }
            s.Included = false;
            s.Order = 100 + next++;
        }
        if (sections.All(x => !x.Included)) return "the outline needs at least one section";
        Outline.Renumber(sections);

        // Tasks of excluded sections are closed; their work stays.
        var excludedIds = sections.Where(x => !x.Included && x.Id != 0).Select(x => x.Id).ToList();
        foreach (var t in await db.Tasks.Where(t => t.ProjectId == project.Id && excludedIds.Contains(t.SectionId) && t.Status == "open").ToListAsync())
            t.Status = "done";

        if (req.PageLimit is { } pl) project.PageLimit = pl > 0 ? pl : null;
        if (req.Instructions is not null) project.OutlineInstructions = string.IsNullOrWhiteSpace(req.Instructions) ? null : req.Instructions.Trim();
        if (req.Confirm == true) project.OutlineStatus = OutlineStatus.Confirmed;
        else if (project.OutlineStatus == OutlineStatus.None) project.OutlineStatus = OutlineStatus.Proposed;
        return null;
    }

    /// <summary>
    /// Sets the client-specific checklist from texts ("!" prefix = weight 2). Unchanged texts keep their key, so their
    /// item state stays; new ones get user-N keys. Items and readiness follow at once. Returns true when it changed.
    /// </summary>
    private static bool SetChecklist(Section s, List<string> texts, SectionConfig cfg)
    {
        var wanted = texts.Select(t => t.Trim()).Where(t => t.Length > 0 && t != "!").Take(8)
            .Select(t => t.StartsWith('!') ? (Text: t[1..].Trim(), Weight: 2) : (Text: t, Weight: 1)).ToList();
        var old = s.ExtraChecklist;
        if (wanted.Count == old.Count && wanted.Zip(old).All(x => x.First.Text == x.Second.Text && x.First.Weight == x.Second.Weight)) return false;
        s.ExtraChecklist = Outline.MergeItems(old, wanted, Outline.UserItemPrefix);
        Outline.SyncItems(s, Outline.EffectiveChecklist(cfg, s));
        if (s.Status is not SectionStatus.Pending) Readiness.Apply(s);
        return true;
    }

    private async Task SetStatusAsync(int projectId, bool fallback)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NoClueDb>();
        var p = await db.Projects.FirstOrDefaultAsync(x => x.Id == projectId);
        if (p is null || p.OutlineStatus != OutlineStatus.Planning) return;
        p.OutlineStatus = _previous.TryRemove(projectId, out var prev) ? prev : OutlineStatus.None;
        await db.SaveChangesAsync();
    }

    private static string Core(string? author) => string.IsNullOrWhiteSpace(author) ? "Someone" : author.Trim();
}
