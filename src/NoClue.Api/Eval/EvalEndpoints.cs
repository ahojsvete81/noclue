using NoClue.Api.Agents;

namespace NoClue.Api.Eval;

public record EvalRunRequest(List<string>? Cases, bool? Parallel);

/// <summary>One line per case for the run list.</summary>
public record EvalCaseLine(string CaseId, string Status, string? Stage, int? ProjectId, int? TruthPct, int? Contradicted, int? UnsourcedFigures,
    int? FlaggedFigures, int? TbdLeft, int? Questions, int? Unknown, int? JudgePct, int? OutlinePct, int? UnrequestedOfSize, string? Traps,
    int? ReadinessAfterAnalysis, int? ReadinessFinal, double? DurationS, int LlmCalls, string? Error);
public record EvalRunLine(string Id, string Status, DateTime StartedAt, DateTime? FinishedAt, string Model, int Rounds, List<EvalCaseLine> Cases);
public record EvalCaseInfo(string Id, string Name, string? Description, int Files, int Truth, int Expected, int Traps, int RequestedParts, string? Error);

/// <summary>Evaluation loop (DR-06): services and routes. See docs/api.md, "Evaluation loop".</summary>
public static class EvalEndpoints
{
    public static IServiceCollection AddEvalServices(this IServiceCollection services, IConfiguration config)
    {
        var options = new EvalOptions();
        config.GetSection("Eval").Bind(options);
        services.AddSingleton(options);
        // Every LLM call is metered per eval case (no effect outside a case run). Registered after AddAgentServices, so it wins.
        services.AddSingleton<LlmClient>();
        services.AddSingleton<ILlmClient>(sp => new MeteredLlmClient(sp.GetRequiredService<LlmClient>()));
        services.AddScoped<SimulatedExpert>();
        services.AddScoped<EvalJudge>();
        services.AddSingleton<EvalRunner>();
        return services;
    }

    public static RouteGroupBuilder MapEvalEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/eval/cases", (EvalRunner runner, IWebHostEnvironment env) =>
        {
            var cases = runner.Cases(out var errors);
            return Results.Ok(new
            {
                dir = runner.Dir,
                errors,
                cases = cases.Select(c =>
                {
                    string? error = null;
                    var files = 0;
                    try { files = EvalCases.ResolveFiles(c, env.ContentRootPath).Count; }
                    catch (FileNotFoundException ex) { error = ex.Message; }
                    return new EvalCaseInfo(c.Id, c.Name, c.Description, files, c.Truth.Count, c.Truth.Count(t => t.Expected), c.Traps.Count, c.RequestedParts.Count, error);
                }).ToList(),
            });
        });

        api.MapPost("/eval/runs", (EvalRunRequest? req, EvalRunner runner) =>
        {
            var (run, error) = runner.Start(req?.Cases, req?.Parallel ?? false);
            return run is null ? Results.BadRequest(new { message = error }) : Results.Accepted($"/api/eval/runs/{run.Id}", Line(run));
        });

        api.MapPost("/eval/runs/{id}/rescore", (string id, EvalRunner runner) =>
        {
            var (run, error) = runner.Rescore(id);
            return run is null ? Results.BadRequest(new { message = error }) : Results.Accepted($"/api/eval/runs/{run.Id}", Line(run));
        });

        api.MapGet("/eval/runs", (EvalRunner runner) => runner.List().Select(Line).ToList());

        api.MapGet("/eval/runs/{id}", (string id, EvalRunner runner) => runner.Get(id) is { } r ? Results.Ok(r) : Results.NotFound());

        api.MapGet("/eval/runs/{id}/summary", (string id, EvalRunner runner) =>
            runner.Summary(id) is { } md ? Results.Text(md, "text/markdown; charset=utf-8") : Results.NotFound());

        return api;
    }

    private static EvalRunLine Line(EvalRunReport r) => new(r.Id, r.Status, r.StartedAt, r.FinishedAt, r.Model, r.Rounds,
        r.Cases.Select(c => new EvalCaseLine(c.CaseId, c.Status, c.Stage, c.ProjectId, c.Truth?.CoveragePct, c.Truth?.Contradicted,
            c.Final?.UnsourcedFigures, c.Final?.FlaggedFigures, c.Final?.TbdMarkers, c.Questions?.Asked, c.Questions?.Unknown, c.Judge?.ScorePct,
            c.Outline?.CoveragePct, c.Outline?.UnrequestedOfSize, c.Traps.Count == 0 ? null : $"{c.Traps.Count(t => t.Pass)}/{c.Traps.Count}",
            c.AfterAnalysis?.ReadinessAvg, c.Final?.ReadinessAvg, c.DurationS, c.Llm.Calls, c.Error)).ToList());
}
