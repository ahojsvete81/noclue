using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using NoClue.Api.Data;

namespace NoClue.Api.Agents;

// Agents track. See docs/api.md, "Agents routes".
public static class AgentEndpoints
{
    public static RouteGroupBuilder MapAgentEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/llm/ping", async (ILlmClient llm, CancellationToken ct) =>
        {
            var sw = Stopwatch.StartNew();
            try
            {
                var r = await llm.ChatAsync([new LlmMessage("user", "Reply with one short line: Proposal Manager is online.")], [], null, ct);
                return Results.Ok(new { ok = true, model = llm.Model, reply = r.Content?.Trim() ?? "", ms = sw.ElapsedMilliseconds });
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return Results.Ok(new { ok = false, model = llm.Model, reply = EventWriter.Trim(ex.Message, 400), ms = sw.ElapsedMilliseconds });
            }
        });

        api.MapPost("/projects/{id:int}/analyze", async (int id, NoClueDb db, AnalysisRunner runner, OutlineService outline) =>
        {
            if (!await db.Projects.AnyAsync(p => p.Id == id)) return Results.NotFound();
            if (outline.IsRunning(id)) return Results.Accepted(value: new { started = false, reason = "the outline is being proposed" });
            var started = runner.StartProject(id);
            return Results.Accepted(value: started ? new { started = true } : (object)new { started = false, reason = "analysis already running" });
        });

        api.MapPost("/sections/{id:int}/analyze", async (int id, NoClueDb db, AnalysisRunner runner) =>
        {
            var s = await db.Sections.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (s is null) return Results.NotFound();
            if (!s.Included) return Results.BadRequest(new { message = "This section is not part of the outline; include it first." });
            if (runner.IsRunning(s.ProjectId)) return Results.Accepted(value: new { started = false, reason = "project analysis is running" });
            var started = runner.StartSection(id);
            return Results.Accepted(value: started ? new { started = true } : (object)new { started = false, reason = "section is already being drafted" });
        });

        api.MapPost("/sections/{id:int}/review-answers", async (int id, NoClueDb db, AnswerReviewer reviewer) =>
        {
            if (!await db.Sections.AnyAsync(x => x.Id == id)) return Results.NotFound();
            reviewer.Schedule(id, immediate: true);
            return Results.Accepted(value: new { started = true });
        });

        api.MapPost("/sections/{id:int}/chat", (int id, ChatRequest req, SectionAssistant assistant, CancellationToken ct)
            => assistant.ChatAsync(id, req, ct));

        api.MapOutlineEndpoints();   // Agents/OutlineEndpoints.cs
        return api;
    }
}
