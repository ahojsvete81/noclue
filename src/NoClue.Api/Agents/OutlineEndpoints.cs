using Microsoft.EntityFrameworkCore;
using NoClue.Api.Data;
using NoClue.Api.Documents;

namespace NoClue.Api.Agents;

/// <param name="Checklist">Client-specific checklist items as texts (null = unchanged); a leading "!" means weight 2.</param>
public record OutlineEditRow(int? Id, string? ConfigKey, string? Title, bool? Included, string? Instructions, List<string>? Checklist = null, string? OutputForm = null,
    int? BudgetPages = null, int? BudgetMinutes = null);
/// <param name="PageLimit">Page limit of the written proposal (null = unchanged, 0 = none).</param>
public record OutlineEditRequest(List<OutlineEditRow>? Sections, bool? Confirm, string? Instructions, string? Author, int? PageLimit = null);
/// <param name="TemplateKey">Template to start from: null = unchanged, "" = let the agent pick one for the tender type.</param>
public record OutlineProposeRequest(string? Instructions, string? Author, string? TemplateKey = null);
/// <param name="TenderType">formal-rfp | invitation-workshop | rfi | framework | other; default: the project's tender type.</param>
public record SaveTemplateRequest(string? Title, string? TenderType, string? Description, string? Author);
/// <summary>The template the current outline starts from. ChosenBy: "bid manager" | "agent".</summary>
public record OutlineTemplateRef(string Key, string Title, string TenderType, bool BuiltIn, string ChosenBy);

public record OutlineSectionView(int Id, string ConfigKey, string TypeTitle, string Number, int Order, string Title, bool Included,
    string? Instructions, string Origin, string? RfpRef, string? OutlineReason, string Status, int ReadinessPct, bool HasContent,
    List<ChecklistItem> ExtraChecklist, string OutputForm, int ContentLength, int? BudgetPages, int? BudgetMinutes, BudgetCheck Size);
public record OutlineTypeView(string Key, string Title, string Summary, bool DefaultIncluded);
/// <param name="DocumentPages">Estimated pages of the written proposal (included document parts).</param>
/// <param name="TemplateKey">The template the bid manager chose (null = the agent picks it for the tender type).</param>
/// <param name="Template">The template the current outline starts from (null = generic default).</param>
public record OutlineView(int ProjectId, string Status, bool Running, string? Instructions, OutlinePlan? Plan,
    List<OutlineSectionView> Sections, List<OutlineTypeView> Types, int? PageLimit, double DocumentPages, int SlideCount,
    string? TenderType = null, string? TemplateKey = null, OutlineTemplateRef? Template = null);

/// <summary>Outline routes (see docs/api.md, "Outline"). Registered from <see cref="AgentEndpoints"/>.</summary>
public static class OutlineEndpoints
{
    public static RouteGroupBuilder MapOutlineEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/projects/{id:int}/outline", async (int id, NoClueDb db, OutlineService outline) =>
        {
            var project = await db.Projects.FindAsync(id);
            if (project is null) return Results.NotFound();
            await Outline.EnsureTypesAsync(db, id);
            await db.SaveChangesAsync();
            return Results.Ok(await ViewAsync(db, project, outline.IsRunning(id)));
        });

        api.MapPost("/projects/{id:int}/outline/propose", async (int id, OutlineProposeRequest? req, NoClueDb db, OutlineService outline, AnalysisRunner runner) =>
        {
            var project = await db.Projects.FindAsync(id);
            if (project is null) return Results.NotFound();
            if (runner.IsRunning(id)) return Results.Conflict(new { message = "The analysis is running; propose the outline afterwards." });
            if (req?.TemplateKey is { } tk && !outline.IsRunning(id))
            {
                var key = tk.Trim();
                if (key.Length > 0 && !await db.OutlineTemplates.AnyAsync(t => t.Key == key))
                    return Results.BadRequest(new { message = $"Unknown outline template '{key}'." });
                project.TemplateKey = key.Length > 0 ? key : null;
                await db.SaveChangesAsync();
            }
            var started = outline.Start(id, req?.Instructions, req?.Author);
            return Results.Accepted(value: started ? new { started = true } : (object)new { started = false, reason = "outline proposal already running" });
        });

        api.MapPut("/projects/{id:int}/outline", async (int id, OutlineEditRequest req, NoClueDb db, OutlineService outline, AnalysisRunner runner) =>
        {
            var project = await db.Projects.FindAsync(id);
            if (project is null) return Results.NotFound();
            if (runner.IsRunning(id) || outline.IsRunning(id)) return Results.Conflict(new { message = "An agent is working on this project; try again when it has finished." });
            var error = await OutlineService.ApplyEditAsync(db, project, req);
            if (error is not null) return Results.BadRequest(new { message = error });
            var who = string.IsNullOrWhiteSpace(req.Author) ? "Someone" : req.Author.Trim();
            db.AgentEvents.Add(new AgentEvent
            {
                ProjectId = id, Kind = "info",
                Message = req.Confirm == true ? $"{who} confirmed the outline" : $"{who} changed the outline",
            });
            await db.SaveChangesAsync();
            return Results.Ok(await ViewAsync(db, project, false));
        });

        // ---------- outline templates per tender type ----------

        api.MapGet("/outline-templates", async (NoClueDb db) => Results.Ok(await Templates.ListAsync(db)));

        api.MapPost("/projects/{id:int}/outline/template", async (int id, SaveTemplateRequest req, NoClueDb db) =>
        {
            var project = await db.Projects.FindAsync(id);
            if (project is null) return Results.NotFound();
            if (string.IsNullOrWhiteSpace(req.Title)) return Results.BadRequest(new { message = "A title for the template is required." });
            var sections = await db.Sections.AsNoTracking().Where(s => s.ProjectId == id).ToListAsync();
            var parts = Templates.PartsFrom(sections);
            if (parts.Count == 0) return Results.BadRequest(new { message = "The outline has no included parts." });
            var keys = await db.OutlineTemplates.Select(t => t.Key).ToListAsync();
            var template = new OutlineTemplate
            {
                Key = Templates.NewKey(req.Title, keys),
                Title = req.Title.Trim(),
                TenderType = TenderType.Normalize(req.TenderType) ?? project.TenderType ?? TenderType.Other,
                Description = string.IsNullOrWhiteSpace(req.Description) ? $"Saved from the proposal '{project.Name}'." : req.Description.Trim(),
                Parts = parts,
                SourceProjectId = project.Id,
                CreatedBy = req.Author?.Trim() ?? "",
            };
            db.OutlineTemplates.Add(template);
            var who = string.IsNullOrWhiteSpace(req.Author) ? "Someone" : req.Author.Trim();
            db.AgentEvents.Add(new AgentEvent
            {
                ProjectId = id, Kind = "info",
                Message = $"{who} saved the outline as template '{template.Title}' ({TenderType.Label(template.TenderType)}, {parts.Count} parts)",
            });
            await db.SaveChangesAsync();
            return Results.Ok(template);
        });

        api.MapDelete("/outline-templates/{key}", async (string key, NoClueDb db) =>
        {
            var t = await db.OutlineTemplates.FindAsync(key);
            if (t is null) return Results.NotFound();
            if (t.BuiltIn) return Results.BadRequest(new { message = "Built-in templates cannot be deleted." });
            db.OutlineTemplates.Remove(t);
            // Projects that chose it fall back to the agent's choice; their sections stay as they are.
            await db.Projects.Where(p => p.TemplateKey == key).ExecuteUpdateAsync(u => u.SetProperty(p => p.TemplateKey, (string?)null));
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        return api;
    }

    /// <summary>The template the outline starts from: the plan's when a plan exists, else the one chosen at creation.</summary>
    private static async Task<OutlineTemplateRef?> TemplateRefAsync(NoClueDb db, Project project, OutlinePlan? plan)
    {
        var key = plan is not null ? plan.TemplateKey : project.TemplateKey;
        if (key is null) return null;
        var t = await db.OutlineTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.Key == key);
        var chosenBy = plan?.TemplateChosenBy ?? "bid manager";
        return t is not null ? new OutlineTemplateRef(t.Key, t.Title, t.TenderType, t.BuiltIn, chosenBy)
            : plan?.TemplateTitle is { } title ? new OutlineTemplateRef(key, title + " (deleted)", plan.TenderType ?? TenderType.Other, false, chosenBy) : null;
    }

    private static async Task<OutlineView> ViewAsync(NoClueDb db, Project project, bool running)
    {
        var types = await db.SectionConfigs.AsNoTracking().OrderBy(c => c.Order).ToListAsync();
        var sections = await db.Sections.AsNoTracking().Where(s => s.ProjectId == project.Id)
            .OrderBy(s => s.Included ? 0 : 1).ThenBy(s => s.Order).ThenBy(s => s.Id).ToListAsync();
        var titles = types.ToDictionary(t => t.Key, t => t.Title);
        var included = sections.Where(s => s.Included).ToList();
        var plan = OutlinePlan.FromJson(project.OutlinePlan);
        var template = await TemplateRefAsync(db, project, plan);
        return new OutlineView(project.Id, project.OutlineStatus, running, project.OutlineInstructions, plan,
            sections.Select(s => new OutlineSectionView(s.Id, s.ConfigKey, titles.GetValueOrDefault(s.ConfigKey, s.ConfigKey), s.Number, s.Order, s.Title,
                s.Included, s.Instructions, s.Origin, s.RfpRef, s.OutlineReason, s.Status, s.ReadinessPct, s.Content.Length > 0, s.ExtraChecklist, s.OutputForm, s.Content.Length,
                s.BudgetPages, s.BudgetMinutes, Budget.Check(s))).ToList(),
            types.Select(t => new OutlineTypeView(t.Key, t.Title, t.Summary, t.DefaultIncluded)).ToList(),
            project.PageLimit, Budget.DocumentPages(included),
            included.Where(s => s.OutputForm == OutputForm.Slides && s.Content.Length > 0).Sum(s => PptxExport.CountSlides(s.Content)),
            project.TenderType, project.TemplateKey, template);
    }
}
