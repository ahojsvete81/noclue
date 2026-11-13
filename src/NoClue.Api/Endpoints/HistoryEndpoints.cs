using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NoClue.Api.Data;

namespace NoClue.Api.Endpoints;

public record VisitRequest(string? Viewer);

/// <summary>Section workspace W1: revisions, last visit per viewer, "what changed since" (see .appdoc/workspace/README.md).</summary>
public static class HistoryEndpoints
{
    public static RouteGroupBuilder MapHistoryEndpoints(this RouteGroupBuilder api)
    {
        api.MapPost("/sections/{id:int}/visit", async (NoClueDb db, int id, VisitRequest req) =>
        {
            if (string.IsNullOrWhiteSpace(req.Viewer)) return Results.BadRequest(new { message = "viewer is required." });
            if (!await db.Sections.AnyAsync(s => s.Id == id)) return Results.NotFound();
            var previous = await SectionHistory.VisitAsync(db, id, req.Viewer);
            return Results.Ok(new { previousVisitAt = previous is { } p ? DateTime.SpecifyKind(p, DateTimeKind.Utc) : (DateTime?)null });
        });

        api.MapGet("/sections/{id:int}/changes", async (NoClueDb db, int id, string? since, string? viewer) =>
        {
            var s = await db.Sections.FirstOrDefaultAsync(x => x.Id == id);
            if (s is null) return Results.NotFound();
            DateTime? from = null;
            if (!string.IsNullOrWhiteSpace(since))
            {
                if (!DateTime.TryParse(since, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var d))
                    return Results.BadRequest(new { message = "since must be an ISO date-time." });
                from = d;
            }
            else if (!string.IsNullOrWhiteSpace(viewer))
                from = await SectionHistory.LastVisitAsync(db, id, viewer);
            return Results.Ok(await SectionHistory.BuildChangesAsync(db, s, from, viewer));
        });

        api.MapGet("/sections/{id:int}/revisions", async (NoClueDb db, int id) =>
        {
            var s = await db.Sections.FirstOrDefaultAsync(x => x.Id == id);
            if (s is null) return Results.NotFound();
            await SectionHistory.EnsureCurrentAsync(db, s);
            var revs = await db.SectionRevisions.AsNoTracking().Where(r => r.SectionId == id).OrderByDescending(r => r.Id).ToListAsync();
            foreach (var r in revs) r.CreatedAt = DateTime.SpecifyKind(r.CreatedAt, DateTimeKind.Utc);
            return Results.Ok(revs);
        });

        return api;
    }
}
