using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NoClue.Api.Agents;
using NoClue.Api.Data;

namespace NoClue.Api.Endpoints;

// Core API track. See docs/api.md for the routes to implement.
public static class SectionEndpoints
{
    public static RouteGroupBuilder MapSectionEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/sections/{id:int}", async (NoClueDb db, int id) =>
        {
            var s = await db.Sections.FindAsync(id);
            if (s is null) return Results.NotFound();
            var config = await db.SectionConfigs.FindAsync(s.ConfigKey);
            var owner = s.OwnerExpertId is int oid ? await db.Experts.FindAsync(oid) : null;
            var backupIds = s.BackupExpertIds;
            var backups = backupIds.Count == 0 ? [] : await db.Experts.Where(e => backupIds.Contains(e.Id)).ToListAsync();
            backups = backups.OrderBy(e => backupIds.IndexOf(e.Id)).ToList();
            var patches = await db.SectionPatches.Where(p => p.SectionId == id).OrderBy(p => p.Id).ToListAsync();
            var messages = await db.ChatMessages.Where(m => m.SectionId == id).OrderBy(m => m.Id).ToListAsync();
            var materials = await db.ProjectFiles.Where(f => f.SectionId == id).OrderBy(f => f.Id).Summaries().ToListAsync();
            return Results.Ok(new SectionDetail(s, config, owner, backups, patches, messages, materials));
        });

        api.MapPut("/sections/{id:int}/content", async (NoClueDb db, int id, ContentRequest req) =>
        {
            var s = await db.Sections.FindAsync(id);
            if (s is null) return Results.NotFound();
            if (req.EnforceOwner == true)
            {
                if (s.OwnerExpertId is not int oid)
                    return Results.Json(new { message = "Assign an expert to this section before editing." }, statusCode: StatusCodes.Status403Forbidden);
                var owner = await db.Experts.AsNoTracking().FirstOrDefaultAsync(e => e.Id == oid);
                if (owner is null || !string.Equals(owner.Name, req.Author?.Trim(), StringComparison.OrdinalIgnoreCase))
                    return Results.Json(new { message = $"Only the assigned expert ({owner?.Name ?? "unknown"}) can edit this section." }, statusCode: StatusCodes.Status403Forbidden);
            }
            s.Content = req.Content ?? "";
            s.Version++;
            s.UpdatedAt = DateTime.UtcNow;
            SectionHistory.Record(db, s, ActorKind.Person, Core.Who(req.Author), RevisionOrigin.Manual, "edited by hand");
            db.Log(s.ProjectId, s.Id, $"{Core.Who(req.Author)} edited the content of '{s.Title}' (v{s.Version})");
            await db.SaveChangesAsync();
            return Results.Ok(s);
        });

        api.MapPost("/sections/{id:int}/files", async (NoClueDb db, int id, IFormFile file, [FromForm] string? uploadedBy) =>
        {
            var s = await db.Sections.FindAsync(id);
            if (s is null) return Results.NotFound();
            var (entity, error) = await ProjectEndpoints.ReadUploadAsync(file, uploadedBy);
            if (entity is null) return Results.BadRequest(new { message = error });
            entity.ProjectId = s.ProjectId;
            entity.SectionId = s.Id;
            entity.Kind = "material";
            db.ProjectFiles.Add(entity);
            db.Log(s.ProjectId, s.Id, $"{Core.Who(uploadedBy)} uploaded material '{entity.FileName}' to '{s.Title}'");
            await db.SaveChangesAsync();
            return Results.Ok(entity.ToSummary());
        }).DisableAntiforgery();

        api.MapPost("/sections/{id:int}/items/{key}/approve", async (NoClueDb db, int id, string key, AuthorRequest req) =>
        {
            var s = await db.Sections.FindAsync(id);
            if (s is null) return Results.NotFound();
            var item = s.Items.FirstOrDefault(i => i.Key == key);
            if (item is null) return Results.NotFound(new { message = $"Item '{key}' not found." });
            item.State = ItemState.Approved;
            s.Touch();
            db.Log(s.ProjectId, s.Id, $"{Core.Who(req.Author)} approved item '{item.Text}'");
            await db.SaveChangesAsync();
            return Results.Ok(s);
        });

        // Agents track (answer review): the answer is recorded and reviewed by the agent; items and readiness
        // change only when the agent's proposed change is accepted.
        api.MapPost("/sections/{id:int}/questions/{qid}/answer", async (NoClueDb db, AnswerReviewer reviewer, int id, string qid, AnswerRequest req) =>
        {
            var s = await db.Sections.FindAsync(id);
            if (s is null) return Results.NotFound();
            var q = s.Questions.FirstOrDefault(x => x.Id == qid);
            if (q is null) return Results.NotFound(new { message = $"Question '{qid}' not found." });
            if (string.IsNullOrWhiteSpace(req.Answer)) return Results.BadRequest(new { message = "Answer is required." });
            var author = Core.Who(req.Author);
            q.Status = "answered";
            q.Answer = req.Answer.Trim();
            q.AnsweredBy = author;
            q.AnsweredAt = DateTime.UtcNow;
            q.AgentVerdict = AnswerVerdict.Pending;
            q.AgentNote = null;
            q.PatchId = null;
            s.UpdatedAt = DateTime.UtcNow;
            var shortQ = q.Text.Length <= 90 ? q.Text : q.Text[..89] + "…";
            db.Log(s.ProjectId, s.Id, $"{author} answered '{shortQ}' in {s.Title} · the agent will review it");

            // Close (or shrink) the "Answer N questions" task of the assignee and of the person answering.
            var people = new HashSet<int>();
            if (q.AssigneeExpertId is int a) people.Add(a);
            var answerer = await db.Experts.AsNoTracking().FirstOrDefaultAsync(e => e.Name == author);
            if (answerer is not null) people.Add(answerer.Id);
            foreach (var pid in people)
                if (await QuestionTasks.SyncAsync(db, s, pid) == "task closed")
                    db.Log(s.ProjectId, s.Id, $"Task of {(await db.Experts.FindAsync(pid))?.Name ?? "expert"} in {s.Title} closed: no open questions left");
            await db.SaveChangesAsync();
            reviewer.Schedule(s.Id);
            return Results.Ok(s);
        });

        api.MapPost("/sections/{id:int}/assign", async (NoClueDb db, int id, AssignRequest req) =>
        {
            var s = await db.Sections.FindAsync(id);
            if (s is null) return Results.NotFound();
            Expert? expert = null;
            if (req.ExpertId is int eid)
            {
                expert = await db.Experts.FindAsync(eid);
                if (expert is null) return Results.NotFound(new { message = $"Expert {eid} not found." });
            }
            s.OwnerExpertId = expert?.Id;
            s.OwnerReason = expert is null ? null : "Assigned manually";
            s.UpdatedAt = DateTime.UtcNow;
            db.Log(s.ProjectId, s.Id, expert is null
                ? $"'{s.Title}' is now unassigned"
                : $"'{s.Title}' assigned to {expert.Name}");
            await db.SaveChangesAsync();
            return Results.Ok(s);
        });

        api.MapPost("/sections/{id:int}/approve", async (NoClueDb db, int id, AuthorRequest req) =>
        {
            var s = await db.Sections.FindAsync(id);
            if (s is null) return Results.NotFound();
            s.Status = SectionStatus.Approved;
            s.UpdatedAt = DateTime.UtcNow;
            db.Log(s.ProjectId, s.Id, $"{Core.Who(req.Author)} approved section '{s.Title}'");
            await db.SaveChangesAsync();
            return Results.Ok(s);
        });

        api.MapPost("/patches/{id:int}/accept", async (NoClueDb db, SectionScorer scorer, int id, AuthorRequest req) =>
        {
            var p = await db.SectionPatches.FindAsync(id);
            if (p is null) return Results.NotFound();
            var s = await db.Sections.FindAsync(p.SectionId);
            if (s is null) return Results.NotFound(new { message = "Section of the patch not found." });
            if (p.Status != "proposed")
                return Results.Conflict(new { message = $"Patch is already {p.Status}." });
            if (p.BaseVersion != s.Version)
                return Results.Conflict(new { message = $"Section changed since the patch was proposed (patch is based on v{p.BaseVersion}, section is v{s.Version})." });

            if (p.NewContent is not null) s.Content = p.NewContent;
            foreach (var u in p.ItemUpdates)
            {
                var item = s.Items.FirstOrDefault(i => i.Key == u.Key);
                if (item is null) continue;
                if (!string.IsNullOrEmpty(u.State)) item.State = u.State;
                if (u.Note is not null) item.Note = u.Note;
                if (u.Sources.Count > 0) item.Sources = u.Sources.Select(x => new SourceRef { Kind = x.Kind, Ref = x.Ref, Quote = x.Quote }).ToList();
                // rule: an item is sourced only with a source
                if (item.State == ItemState.Sourced && item.Sources.Count == 0) item.State = ItemState.Drafted;
            }
            s.Version++;
            s.Touch();
            await SectionHistory.RecordPatchAsync(db, s, p);   // author = AI; who accepted it is p.DecidedBy (a separate change event)
            var author = Core.Who(req.Author);
            p.Status = "accepted";
            p.DecidedBy = author;
            p.DecidedAt = DateTime.UtcNow;
            db.Log(s.ProjectId, s.Id, $"{author} accepted a patch to '{s.Title}': {p.Summary}");
            if (p.Origin == "answers")
                foreach (var u in p.ItemUpdates)
                {
                    var item = s.Items.FirstOrDefault(i => i.Key == u.Key);
                    db.Log(s.ProjectId, s.Id, $"{item?.Text ?? u.Key} → {item?.State ?? u.State}" + (string.IsNullOrWhiteSpace(u.Reason) ? "" : $": {u.Reason}"));
                }
            await db.SaveChangesAsync();
            // an accepted Improve with AI change is re-scored (W5); other changes are scored on demand only (cost)
            if (p.Origin == PatchOrigin.Improve) scorer.Start(s.Id, ScoreTrigger.Accept, $"after accepting change #{p.Id}", p.Id);
            return Results.Ok(new { patch = p, section = s });
        });

        api.MapPost("/patches/{id:int}/reject", async (NoClueDb db, int id, AuthorRequest req) =>
        {
            var p = await db.SectionPatches.FindAsync(id);
            if (p is null) return Results.NotFound();
            var s = await db.Sections.FindAsync(p.SectionId);
            var author = Core.Who(req.Author);
            p.Status = "rejected";
            p.DecidedBy = author;
            p.DecidedAt = DateTime.UtcNow;
            if (s is not null) db.Log(s.ProjectId, s.Id, $"{author} rejected a patch to '{s.Title}': {p.Summary}");
            if (s is not null && p.Origin == "answers")
                db.Log(s.ProjectId, s.Id, $"The {p.QuestionIds.Count} answer{(p.QuestionIds.Count == 1 ? "" : "s")} behind it stay recorded; edit the section or ask the assistant to use them differently");
            await db.SaveChangesAsync();
            return Results.Ok(p);
        });

        api.MapGet("/tasks", async (NoClueDb db, int? expertId) =>
        {
            var q = db.Tasks.AsQueryable();
            if (expertId is int eid) q = q.Where(t => t.ExpertId == eid);
            var tasks = await q.OrderBy(t => t.Status == "done").ThenByDescending(t => t.CreatedAt).ToListAsync();
            var projectIds = tasks.Select(t => t.ProjectId).Distinct().ToList();
            var sectionIds = tasks.Select(t => t.SectionId).Distinct().ToList();
            var expertIds = tasks.Select(t => t.ExpertId).Distinct().ToList();
            var projects = await db.Projects.Where(p => projectIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name);
            var sections = await db.Sections.Where(s => sectionIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Title);
            var experts = await db.Experts.Where(e => expertIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Name);
            return tasks.Select(t => new TaskView(t,
                projects.GetValueOrDefault(t.ProjectId, ""),
                sections.GetValueOrDefault(t.SectionId, ""),
                experts.GetValueOrDefault(t.ExpertId, ""))).ToList();
        });

        api.MapPost("/tasks/{id:int}/done", async (NoClueDb db, int id) =>
        {
            var t = await db.Tasks.FindAsync(id);
            if (t is null) return Results.NotFound();
            t.Status = "done";
            var expert = await db.Experts.FindAsync(t.ExpertId);
            db.Log(t.ProjectId, t.SectionId, $"{expert?.Name ?? "Expert"} completed task '{t.Title}'");
            await db.SaveChangesAsync();
            return Results.Ok(t);
        });

        return api;
    }
}
