using Microsoft.EntityFrameworkCore;
using NoClue.Api.Agents;
using NoClue.Api.Data;

namespace NoClue.Api.Endpoints;

// Section workspace F1, stream W5: the AI scorecard of a section and "Improve with AI".
// Contract: .appdoc/workspace/README.md ("W5 as built"), routes in docs/api.md.

public record ImproveRequest(string? Author);
public record ScoreRequest(string? Author);

public static class ScoreEndpoints
{
    /// <summary>A Working / Queued agent state older than this is treated as left over from a crash.</summary>
    private static readonly TimeSpan StaleAgentState = TimeSpan.FromMinutes(15);

    public static RouteGroupBuilder MapScoreEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/sections/{id:int}/score", async (NoClueDb db, SectionScorer scorer, int id) =>
        {
            var s = await db.Sections.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (s is null) return Results.NotFound();
            var all = await db.SectionAiScores.AsNoTracking().Where(x => x.SectionId == id).OrderBy(x => x.Id).ToListAsync();
            var latest = all.LastOrDefault();
            return Results.Ok(new ScoreStatusView(id, s.Version, scorer.BusyWith(id) is not null, latest is not null && latest.Version != s.Version,
                latest is null ? null : SectionScoreView.From(latest),
                all.Select(x => new ScoreHistoryPoint(x.Id, x.Version, DateTime.SpecifyKind(x.CreatedAt, DateTimeKind.Utc), x.Overall, x.Trigger, x.Note)).ToList()));
        });

        api.MapPost("/sections/{id:int}/score", async (NoClueDb db, SectionScorer scorer, AnalysisRunner runner, int id, ScoreRequest? req) =>
        {
            var s = await db.Sections.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (s is null) return Results.NotFound();
            if (s.Content.Trim().Length == 0) return Results.BadRequest(new { message = "The section has no content to score yet." });
            if (Busy(s, scorer, runner) is { } busy) return Results.Conflict(new { message = busy });
            var who = string.IsNullOrWhiteSpace(req?.Author) ? null : req.Author.Trim();
            return scorer.Start(id, ScoreTrigger.Manual, who is null ? "on request" : $"requested by {who}")
                ? Results.Accepted(value: new { started = true })
                : Results.Conflict(new { message = "The AI is already scoring or improving this section." });
        });

        api.MapGet("/sections/{id:int}/improve", async (NoClueDb db, int id) =>
        {
            if (!await db.Sections.AnyAsync(x => x.Id == id)) return Results.NotFound();
            var rounds = await db.SectionImproveRounds.AsNoTracking().Where(x => x.SectionId == id).OrderByDescending(x => x.Id).Take(10).ToListAsync();
            foreach (var r in rounds)
            {
                r.CreatedAt = DateTime.SpecifyKind(r.CreatedAt, DateTimeKind.Utc);
                if (r.FinishedAt is { } f) r.FinishedAt = DateTime.SpecifyKind(f, DateTimeKind.Utc);
            }
            return Results.Ok(rounds);
        });

        api.MapPost("/sections/{id:int}/improve", async (NoClueDb db, SectionScorer scorer, SectionImprover improver, AnalysisRunner runner, int id, ImproveRequest? req) =>
        {
            var s = await db.Sections.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (s is null) return Results.NotFound();
            if (!s.Included) return Results.BadRequest(new { message = "This section is not part of the outline." });
            if (s.Content.Trim().Length == 0) return Results.BadRequest(new { message = "The section has no content to improve yet; draft it first." });
            if (Busy(s, scorer, runner) is { } busy) return Results.Conflict(new { message = busy });
            var waiting = await db.SectionPatches.AsNoTracking()
                .Where(p => p.SectionId == id && p.Status == "proposed" && p.Origin == PatchOrigin.Improve).OrderByDescending(p => p.Id).FirstOrDefaultAsync();
            if (waiting is not null)
                return Results.Conflict(new { message = $"Change #{waiting.Id} from the last Improve with AI round is waiting for your decision; accept or reject it first.", patchId = waiting.Id });
            var author = Core.Who(req?.Author);

            // stop rule on a fresh score: answered right away, no LLM call
            var latest = await db.SectionAiScores.AsNoTracking().Where(x => x.SectionId == id).OrderByDescending(x => x.Id).FirstOrDefaultAsync();
            if (latest is not null && latest.Version == s.Version)
            {
                var stop = await SectionImprover.StopCheckAsync(db, s, latest);
                if (stop.Stop)
                {
                    db.SectionImproveRounds.Add(new SectionImproveRound
                    {
                        SectionId = id, Author = author, Status = ImproveStatus.Stopped, FinishedAt = DateTime.UtcNow,
                        ScoreId = latest.Id, ScoreBefore = latest.Overall, Message = stop.Message, OpenPoints = stop.OpenPoints,
                    });
                    db.Log(s.ProjectId, s.Id, $"{s.Title} · Improve with AI stopped for {author}: {EventWriter.Trim(stop.Message!, 500)}");
                    await db.SaveChangesAsync();
                    return Results.Ok(new { started = false, stopped = true, message = stop.Message, openPoints = stop.OpenPoints });
                }
            }

            if (!scorer.TryEnter(id, "improving")) return Results.Conflict(new { message = "The AI is already scoring or improving this section." });
            try
            {
                var round = new SectionImproveRound { SectionId = id, Author = author };
                db.SectionImproveRounds.Add(round);
                await db.SaveChangesAsync();
                improver.Start(round.Id, id, author);
                return Results.Accepted(value: new { started = true, roundId = round.Id });
            }
            catch
            {
                scorer.Leave(id);
                throw;
            }
        });

        return api;
    }

    /// <summary>Why no new AI job may start on the section now, or null.</summary>
    public static string? Busy(Section s, SectionScorer scorer, AnalysisRunner runner)
    {
        if (scorer.BusyWith(s.Id) is { } what) return $"The AI is already {what} this section.";
        if (runner.IsRunning(s.ProjectId)) return "The analysis of the project is running; wait until it has finished.";
        if (s.AgentState is AgentStates.Working or AgentStates.Queued && s.AgentUpdatedAt is { } at && DateTime.UtcNow - at < StaleAgentState)
            return $"An agent is working on this section{(string.IsNullOrWhiteSpace(s.AgentNote) ? "" : $": {s.AgentNote}")}. Try again when it has finished.";
        return null;
    }
}
