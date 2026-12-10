using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using NoClue.Api.Data;
using NoClue.Api.Eval;

namespace NoClue.Api.Agents;

/// <summary>
/// Live AI scorecard of a section (workspace W5): runs <see cref="SectionJudge"/> on the current content and stores the
/// result in SectionAiScores. Scores once per section at the end of an analysis, on request, at the start of an improve
/// round (when the stored score is stale) and after an improve patch was accepted — never on every edit (cost).
/// Singleton; every run has its own DI scope. One agent job per section at a time (<see cref="TryEnter"/>).
/// </summary>
public sealed class SectionScorer(IServiceScopeFactory scopes, EventWriter events, LlmOptions options, IConfiguration config,
    IHostApplicationLifetime life, ILogger<SectionScorer> log)
{
    /// <summary>The generic criterion when neither the brief nor the case gives evaluation criteria (as in the eval loop).</summary>
    public static readonly JudgeCriterion GenericCriterion = new("C1", "Overall fit to what the client asked for: completeness, concreteness, credibility", null);

    private readonly ConcurrentDictionary<int, string> _busy = new();

    /// <summary>Score every included section at the end of an analysis (config <c>Score:AfterAnalysis</c>, default true).</summary>
    public bool AfterAnalysis => config.GetValue("Score:AfterAnalysis", true);

    /// <summary>What the scorer / improver is doing with the section right now, or null.</summary>
    public string? BusyWith(int sectionId) => _busy.TryGetValue(sectionId, out var w) ? w : null;

    public bool TryEnter(int sectionId, string what) => _busy.TryAdd(sectionId, what);
    public void Leave(int sectionId) => _busy.TryRemove(sectionId, out _);

    /// <summary>Starts a background score of the section. False when a score / improve round already runs on it.</summary>
    public bool Start(int sectionId, string trigger, string? note, int? patchId = null)
    {
        if (!TryEnter(sectionId, "scoring")) return false;
        _ = Task.Run(async () =>
        {
            try
            {
                await AgentStatus.SetAsync(scopes, sectionId, AgentStates.Working, "Scoring the section against the client's criteria");
                var s = await ScoreAsync(sectionId, trigger, note, patchId, life.ApplicationStopping);
                await AgentStatus.SetAsync(scopes, sectionId, AgentStates.Idle, $"AI score {Show(s.Overall)} / 100");
            }
            catch (Exception ex)
            {
                log.LogError(ex, "Scoring section {Id} failed", sectionId);
                await AgentStatus.SetAsync(scopes, sectionId, AgentStates.Idle, $"Scoring failed: {EventWriter.Trim(ex.Message, 160)}");
                await ErrorEventAsync(sectionId, ex);
            }
            finally { Leave(sectionId); }
        });
        return true;
    }

    /// <summary>
    /// Scores the current content of the section and stores it. The caller holds the section (<see cref="TryEnter"/>) or
    /// knows nothing else runs on it. Throws when the judge fails.
    /// </summary>
    /// <param name="patchId">for <see cref="ScoreTrigger.Accept"/>: the accepted improve patch (its round gets ScoreAfter)</param>
    public async Task<SectionAiScore> ScoreAsync(int sectionId, string trigger, string? note, int? patchId, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NoClueDb>();
        var s = await db.Sections.AsNoTracking().FirstAsync(x => x.Id == sectionId, ct);
        var project = await db.Projects.AsNoTracking().FirstAsync(p => p.Id == s.ProjectId, ct);
        var cfg = await db.SectionConfigs.AsNoTracking().FirstOrDefaultAsync(c => c.Key == s.ConfigKey, ct);
        var brief = RfpBrief.FromJson(project.RfpBrief);
        var criteria = SectionJudge.CriteriaFrom(brief);
        if (criteria.Count == 0) criteria = [GenericCriterion];
        else if (SectionJudge.IsPriceOnly(criteria)) criteria = [.. criteria, SectionJudge.QualityCriterion];
        var tender = brief?.Format() ?? string.Join("\n", await db.ProjectFiles.AsNoTracking()
            .Where(f => f.ProjectId == s.ProjectId && f.Kind == "rfp").Select(f => f.Text).ToListAsync(ct));
        var covered = SectionJudge.CoveredBy(s, OutlinePlan.FromJson(project.OutlinePlan));

        var judge = scope.ServiceProvider.GetRequiredService<SectionJudge>();
        var r = await judge.ScoreAsync(s, cfg, tender, criteria, covered, ct);

        var previous = await db.SectionAiScores.AsNoTracking().Where(x => x.SectionId == sectionId).OrderByDescending(x => x.Id).FirstOrDefaultAsync(ct);
        var score = new SectionAiScore
        {
            SectionId = sectionId, Version = s.Version, CreatedAt = DateTime.UtcNow, Overall = r.Overall,
            PerCriterion = r.PerCriterion, Findings = r.Findings, Trigger = trigger, Note = note,
        };
        db.SectionAiScores.Add(score);
        if (trigger == ScoreTrigger.Accept && patchId is { } pid
            && await db.SectionImproveRounds.FirstOrDefaultAsync(x => x.SectionId == sectionId && x.PatchId == pid, ct) is { } round)
            round.ScoreAfter = r.Overall;
        await db.SaveChangesAsync(ct);

        var kinds = r.Findings.GroupBy(f => f.Kind).Select(g => $"{g.Count()} {g.Key}");
        await events.WriteAsync(s.ProjectId, s.Id, "result",
            $"{s.Title} · {Trend(previous?.Overall, r.Overall, previous is not null)} (v{s.Version}{(note is null ? "" : ", " + note)})" +
            (r.Findings.Count == 0 ? "" : $" · findings: {string.Join(", ", kinds)}"));
        return score;
    }

    /// <summary>
    /// End of an analysis: scores every included section with content once, at most <c>Llm:MaxConcurrency</c> at a
    /// time. A failed section does not stop the others. Writes one summary event with the number of LLM calls.
    /// </summary>
    public async Task ScoreProjectAsync(int projectId, CancellationToken ct)
    {
        List<(int Id, string Title)> sections;
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NoClueDb>();
            sections = (await db.Sections.AsNoTracking().Where(s => s.ProjectId == projectId && s.Included && s.Content != "")
                .OrderBy(s => s.Order).Select(s => new { s.Id, s.Title }).ToListAsync(ct)).Select(x => (x.Id, x.Title)).ToList();
        }
        if (sections.Count == 0) return;
        await events.WriteAsync(projectId, null, "info", $"AI score · scoring {sections.Count} parts against the client's criteria");

        // count this step's LLM calls on their own, then add them to an outer meter (eval case) if there is one
        var outer = MeteredLlmClient.Current;
        var usage = new LlmUsage();
        MeteredLlmClient.Current = usage;
        var scores = new ConcurrentBag<int?>();
        var failed = 0;
        try
        {
            await Parallel.ForEachAsync(sections, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, options.MaxConcurrency), CancellationToken = ct },
                async (s, token) =>
                {
                    if (!TryEnter(s.Id, "scoring")) return;
                    try { scores.Add((await ScoreAsync(s.Id, ScoreTrigger.Analysis, "after the analysis", null, token)).Overall); }
                    catch (Exception ex) when (!token.IsCancellationRequested)
                    {
                        Interlocked.Increment(ref failed);
                        log.LogError(ex, "Scoring section {Id} after the analysis failed", s.Id);
                        await ErrorEventAsync(s.Id, ex);
                    }
                    finally { Leave(s.Id); }
                });
        }
        finally
        {
            MeteredLlmClient.Current = outer;
            if (outer is not null)
                lock (outer) { outer.Calls += usage.Calls; outer.TokensIn += usage.TokensIn; outer.TokensOut += usage.TokensOut; }
        }
        var values = scores.OfType<int>().ToList();
        await events.WriteAsync(projectId, null, "result",
            $"AI score · {scores.Count} of {sections.Count} parts scored" + (values.Count == 0 ? "" : $" · average {values.Average():0} / 100") +
            (failed > 0 ? $" · {failed} failed" : "") + $" · {usage.Calls} LLM calls");
    }

    // ---------- helpers ----------

    public static string Show(int? overall) => overall?.ToString() ?? "–";

    /// <summary>"AI score 64 → 72" (first score: "AI score 64").</summary>
    public static string Trend(int? before, int? now, bool hadBefore)
        => hadBefore ? $"AI score {Show(before)} → {Show(now)}" : $"AI score {Show(now)}";

    private async Task ErrorEventAsync(int sectionId, Exception ex)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NoClueDb>();
        var s = await db.Sections.AsNoTracking().FirstOrDefaultAsync(x => x.Id == sectionId);
        if (s is not null) await events.WriteAsync(s.ProjectId, s.Id, "error", $"{s.Title} · AI score failed: {EventWriter.Trim(ex.Message, 300)}");
    }
}
