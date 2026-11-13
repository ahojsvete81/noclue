using Microsoft.EntityFrameworkCore;
using NoClue.Api.Data;

namespace NoClue.Api.Agents;

/// <param name="Checklist">Client-specific checklist items as texts (null = unchanged); a leading "!" means weight 2.</param>
public record OutlineEditRow(int? Id, string? ConfigKey, string? Title, bool? Included, string? Instructions, List<string>? Checklist = null);
public record OutlineEditRequest(List<OutlineEditRow>? Sections, bool? Confirm, string? Instructions, string? Author);
public record OutlineProposeRequest(string? Instructions, string? Author);

public record OutlineSectionView(int Id, string ConfigKey, string TypeTitle, string Number, int Order, string Title, bool Included,
    string? Instructions, string Origin, string? RfpRef, string? OutlineReason, string Status, int ReadinessPct, bool HasContent,
    List<ChecklistItem> ExtraChecklist);
public record OutlineTypeView(string Key, string Title, string Summary, bool DefaultIncluded);
public record OutlineView(int ProjectId, string Status, bool Running, string? Instructions, OutlinePlan? Plan,
    List<OutlineSectionView> Sections, List<OutlineTypeView> Types);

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
            if (!await db.Projects.AnyAsync(p => p.Id == id)) return Results.NotFound();
            if (runner.IsRunning(id)) return Results.Conflict(new { message = "The analysis is running; propose the outline afterwards." });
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

        return api;
    }

    private static async Task<OutlineView> ViewAsync(NoClueDb db, Project project, bool running)
    {
        var types = await db.SectionConfigs.AsNoTracking().OrderBy(c => c.Order).ToListAsync();
        var sections = await db.Sections.AsNoTracking().Where(s => s.ProjectId == project.Id)
            .OrderBy(s => s.Included ? 0 : 1).ThenBy(s => s.Order).ThenBy(s => s.Id).ToListAsync();
        var titles = types.ToDictionary(t => t.Key, t => t.Title);
        return new OutlineView(project.Id, project.OutlineStatus, running, project.OutlineInstructions, OutlinePlan.FromJson(project.OutlinePlan),
            sections.Select(s => new OutlineSectionView(s.Id, s.ConfigKey, titles.GetValueOrDefault(s.ConfigKey, s.ConfigKey), s.Number, s.Order, s.Title,
                s.Included, s.Instructions, s.Origin, s.RfpRef, s.OutlineReason, s.Status, s.ReadinessPct, s.Content.Length > 0, s.ExtraChecklist)).ToList(),
            types.Select(t => new OutlineTypeView(t.Key, t.Title, t.Summary, t.DefaultIncluded)).ToList());
    }
}
