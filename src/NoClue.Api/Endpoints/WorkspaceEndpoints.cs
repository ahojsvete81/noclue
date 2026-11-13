using Microsoft.EntityFrameworkCore;
using NoClue.Api.Agents;
using NoClue.Api.Data;

namespace NoClue.Api.Endpoints;

// Section workspace F1, stream W2: expectations + gates, the expert's review with the final verdict.
// Contract: .appdoc/workspace/README.md, routes in docs/api.md.

public record SectionReviewView(int SectionId, string Author, List<ScoreView> Scores, string? Verdict, string? Comment,
    List<string> OverriddenGates, DateTime UpdatedAt)
{
    public static SectionReviewView From(SectionReview r) => new(r.SectionId, r.Author,
        r.Scores.Select(x => new ScoreView(x.CriterionId, x.Score, x.Comment)).ToList(), r.Verdict, r.Comment, r.OverriddenGates, r.UpdatedAt);
}

public record ScoreView(string CriterionId, int Score, string? Comment);

public record ReviewRequest(string? Author, List<ScoreInput>? Scores, string? Verdict, string? Comment, bool? Override);

/// <param name="Score">1–5; null removes the expert's score for the criterion</param>
public record ScoreInput(string? CriterionId, int? Score, string? Comment);

public static class WorkspaceEndpoints
{
    public static RouteGroupBuilder MapWorkspaceEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/sections/{id:int}/expectations", async (NoClueDb db, IWebHostEnvironment env, int id) =>
        {
            var ctx = await LoadAsync(db, env, id);
            return ctx is null ? Results.NotFound() : Results.Ok(ctx.Value.View);
        });

        // W6: the annotated section editor — paragraph states, highlighted spans, ghost blocks, status summary
        api.MapGet("/sections/{id:int}/annotations", async (NoClueDb db, IWebHostEnvironment env, SectionScorer scorer, int id) =>
        {
            var ctx = await LoadAsync(db, env, id);
            if (ctx is null) return Results.NotFound();
            var (s, view, _) = ctx.Value;
            var project = await db.Projects.AsNoTracking().FirstAsync(p => p.Id == s.ProjectId);
            var outline = await db.Sections.AsNoTracking().Where(x => x.ProjectId == s.ProjectId && x.Included).ToListAsync();
            var score = await db.SectionAiScores.AsNoTracking().Where(x => x.SectionId == id).OrderByDescending(x => x.Id).FirstOrDefaultAsync();
            var patches = await db.SectionPatches.AsNoTracking().Where(p => p.SectionId == id && p.Status == "proposed").ToListAsync();
            var revision = await db.SectionRevisions.AsNoTracking().Where(r => r.SectionId == id).OrderByDescending(r => r.Id).FirstOrDefaultAsync();
            var round = await db.SectionImproveRounds.AsNoTracking().Where(r => r.SectionId == id && r.Status == ImproveStatus.Running)
                .OrderByDescending(r => r.Id).FirstOrDefaultAsync();
            return Results.Ok(Annotations.Build(new Annotations.Input(s, outline, RfpBrief.FromJson(project.RfpBrief), view, score, patches,
                revision, Activity(s, scorer.BusyWith(id), round))));
        });

        api.MapGet("/sections/{id:int}/review", async (NoClueDb db, int id) =>
        {
            if (!await db.Sections.AnyAsync(s => s.Id == id)) return Results.NotFound();
            var r = await db.SectionReviews.AsNoTracking().FirstOrDefaultAsync(x => x.SectionId == id);
            return r is null ? Results.Content("null", "application/json") : Results.Ok(SectionReviewView.From(r));
        });

        api.MapPut("/sections/{id:int}/review", async (NoClueDb db, IWebHostEnvironment env, int id, ReviewRequest req) =>
        {
            var ctx = await LoadAsync(db, env, id);
            if (ctx is null) return Results.NotFound();
            var (s, view, review) = ctx.Value;
            var author = Core.Who(req.Author);
            var verdict = req.Verdict?.Trim().ToLowerInvariant();
            if (verdict is "") verdict = null;
            if (verdict is not (null or ReviewVerdict.Approve or ReviewVerdict.Return))
                return Results.BadRequest(new { message = "verdict must be 'approve' or 'return'." });
            var comment = string.IsNullOrWhiteSpace(req.Comment) ? null : req.Comment.Trim();

            // scores: merge by criterion
            var known = view.Criteria.Select(c => c.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var scores = review?.Scores.Select(x => new CriterionScore { CriterionId = x.CriterionId, Score = x.Score, Comment = x.Comment }).ToList() ?? [];
            var scored = new List<string>();
            foreach (var sc in req.Scores ?? [])
            {
                var cid = sc.CriterionId?.Trim().ToUpperInvariant() ?? "";
                if (!known.Contains(cid))
                    return Results.BadRequest(new { message = $"Unknown criterion '{sc.CriterionId}' for this section (known: {(known.Count == 0 ? "none" : string.Join(", ", known))})." });
                scores.RemoveAll(x => string.Equals(x.CriterionId, cid, StringComparison.OrdinalIgnoreCase));
                if (sc.Score is null) { scored.Add($"{cid} cleared"); continue; }
                if (sc.Score is < 1 or > 5) return Results.BadRequest(new { message = $"Score for {cid} must be 1–5." });
                scores.Add(new CriterionScore { CriterionId = cid, Score = sc.Score.Value, Comment = string.IsNullOrWhiteSpace(sc.Comment) ? null : sc.Comment.Trim() });
                scored.Add($"{cid} {sc.Score}/5");
            }
            scores = scores.OrderBy(x => view.Criteria.FindIndex(c => string.Equals(c.Id, x.CriterionId, StringComparison.OrdinalIgnoreCase))).ToList();

            // approve: blocking gates must pass, or the expert overrides them with a comment. Nothing is saved on 409.
            var overridden = review?.OverriddenGates ?? [];
            if (verdict == ReviewVerdict.Approve)
            {
                var failing = view.Gates.Where(g => g.Blocking && !g.Ok).ToList();
                if (failing.Count > 0 && !(req.Override == true && comment is not null))
                {
                    var what = string.Join(", ", failing.Select(g => $"{g.Label} {g.Value}"));
                    var message = req.Override == true
                        ? $"Overriding the gates needs a comment ({what})."
                        : $"Approval blocked by {failing.Count} gate{(failing.Count == 1 ? "" : "s")}: {what}. Fix them, or override with a comment.";
                    return Results.Conflict(new { message, gates = view.Gates });
                }
                overridden = failing.Select(g => g.Key).ToList();
            }
            else if (verdict == ReviewVerdict.Return) overridden = [];

            if (review is null)
            {
                review = new SectionReview { SectionId = s.Id };
                db.SectionReviews.Add(review);
            }
            review.Author = author;
            review.Scores = scores;
            if (verdict is not null) review.Verdict = verdict;
            if (comment is not null || verdict is not null) review.Comment = comment;
            review.OverriddenGates = overridden;
            review.UpdatedAt = DateTime.UtcNow;

            if (scored.Count > 0)
                db.Log(s.ProjectId, s.Id, $"{author} scored '{s.Title}': {string.Join(", ", scored)}");
            if (verdict == ReviewVerdict.Approve)
            {
                s.Status = SectionStatus.Approved;
                s.UpdatedAt = DateTime.UtcNow;
                var gateNote = overridden.Count == 0 ? "" :
                    " overriding gates " + string.Join(", ", view.Gates.Where(g => overridden.Contains(g.Key)).Select(g => $"{g.Label} {g.Value}"));
                db.Log(s.ProjectId, s.Id, $"{author} approved section '{s.Title}' in the review{gateNote}" + (comment is null ? "" : $": {comment}"));
            }
            else if (verdict == ReviewVerdict.Return)
            {
                if (s.Status is not (SectionStatus.Drafting or SectionStatus.Pending)) s.Status = SectionStatus.NeedsExpert;
                s.UpdatedAt = DateTime.UtcNow;
                db.Log(s.ProjectId, s.Id, $"{author} returned section '{s.Title}' for rework" + (comment is null ? "" : $": {comment}"));
            }
            else if (comment is not null)
                db.Log(s.ProjectId, s.Id, $"{author} commented on the review of '{s.Title}': {comment}");

            await db.SaveChangesAsync();
            return Results.Ok(SectionReviewView.From(review));
        });

        return api;
    }

    /// <summary>What the AI is doing on the section right now (W6 status panel).</summary>
    private static AiActivity Activity(Section s, string? busyWith, SectionImproveRound? round)
    {
        static DateTime? Utc(DateTime? d) => d is { } x ? DateTime.SpecifyKind(x, DateTimeKind.Utc) : null;
        if (busyWith == "improving" || round is not null)
            return new AiActivity("improving", s.AgentState == AgentStates.Working && !string.IsNullOrWhiteSpace(s.AgentNote) ? s.AgentNote : "Improve with AI: scoring, fixing what it can, asking you the rest", Utc(round?.CreatedAt));
        if (busyWith is not null) return new AiActivity("scoring", "The AI judge scores the section against the client's criteria", null);
        if (s.Status == SectionStatus.Drafting) return new AiActivity("drafting", s.AgentNote ?? "Drafting the section", Utc(s.AgentUpdatedAt));
        var fresh = s.AgentUpdatedAt is { } at && DateTime.UtcNow - at < TimeSpan.FromMinutes(15);
        if (fresh && s.AgentState is AgentStates.Working or AgentStates.Queued)
            return new AiActivity(s.AgentState!, s.AgentNote, Utc(s.AgentUpdatedAt));
        return new AiActivity("idle", s.AgentNote, Utc(s.AgentUpdatedAt));
    }

    /// <summary>The section, its expectations view (gates included) and the stored review.</summary>
    private static async Task<(Section Section, ExpectationsView View, SectionReview? Review)?> LoadAsync(NoClueDb db, IWebHostEnvironment env, int id)
    {
        var s = await db.Sections.FindAsync(id);
        if (s is null) return null;
        var project = await db.Projects.AsNoTracking().FirstAsync(p => p.Id == s.ProjectId);
        var outline = await db.Sections.AsNoTracking().Where(x => x.ProjectId == s.ProjectId && x.Included).ToListAsync();
        var review = await db.SectionReviews.FirstOrDefaultAsync(r => r.SectionId == id);
        var playbook = Playbooks.Get(env.ContentRootPath, s.ConfigKey);
        // W5: the latest AI score and the decisions of the last finished Improve with AI round
        var aiScore = await db.SectionAiScores.AsNoTracking().Where(x => x.SectionId == id).OrderByDescending(x => x.Id).FirstOrDefaultAsync();
        var decisions = await db.SectionImproveRounds.AsNoTracking().Where(x => x.SectionId == id && x.Status == ImproveStatus.Done)
            .OrderByDescending(x => x.Id).Select(x => x.Decisions).FirstOrDefaultAsync();
        var view = Expectations.Build(s, outline, RfpBrief.FromJson(project.RfpBrief), OutlinePlan.FromJson(project.OutlinePlan), playbook, review, aiScore, decisions);
        return (s, view, review);
    }
}
