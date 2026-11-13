using Microsoft.EntityFrameworkCore;
using NoClue.Api.Agents;
using NoClue.Api.Data;
using NoClue.Api.Endpoints;
using NoClue.Api.Eval;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);

builder.Services.AddDbContext<NoClueDb>(o => o.UseSqlServer(builder.Configuration.GetConnectionString("Db")));
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase);
builder.Services.AddCoreServices();                          // Endpoints/CoreServices.cs  (core API track)
builder.Services.AddAgentServices(builder.Configuration);    // Agents/AgentServices.cs    (agents track)
builder.Services.AddAccessGate();                            // Endpoints/AccessGate.cs    (shared access password)
builder.Services.AddEvalServices(builder.Configuration);     // Eval/EvalEndpoints.cs      (evaluation loop, after the agents)

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<NoClueDb>();
    await Seed.EnsureAsync(db, app.Environment.ContentRootPath);
}

app.UseDefaultFiles();
app.UseStaticFiles();   // built web app (web/dist) can be copied to wwwroot for a single-process demo
app.UseAuthentication();
app.UseAuthorization();

// The SPA shell is public (it holds no data); every /api endpoint sits behind the access password.
var gated = AccessGate.Enabled(app.Configuration, app.Environment);
var api = app.MapGroup("/api");
if (gated) api.RequireAuthorization();
api.MapAccessEndpoints(gated);
api.MapGet("/health", () => Results.Ok(new { ok = true })).AllowAnonymous();
api.MapPost("/admin/reset", async (NoClueDb db, IWebHostEnvironment env) =>
{
    await Seed.EnsureAsync(db, env.ContentRootPath, reset: true);
    return Results.Ok(new { reset = true });
});

api.MapProjectEndpoints();    // Endpoints/ProjectEndpoints.cs   (core API track)
api.MapSectionEndpoints();    // Endpoints/SectionEndpoints.cs   (core API track)
api.MapHistoryEndpoints();    // Endpoints/HistoryEndpoints.cs   (workspace W1: history, visits, changes)
api.MapKnowledgeEndpoints();  // Endpoints/KnowledgeEndpoints.cs (core API track)
api.MapPlaybookEndpoints();   // Endpoints/PlaybookEndpoints.cs  (section playbooks, Playbooks/*.md)
api.MapAgentEndpoints();      // Agents/AgentEndpoints.cs        (agents track)
api.MapEvalEndpoints();       // Eval/EvalEndpoints.cs           (evaluation loop)
api.MapWorkspaceEndpoints();  // Endpoints/WorkspaceEndpoints.cs (section workspace W2: expectations, gates, review)
api.MapScoreEndpoints();      // Endpoints/ScoreEndpoints.cs     (section workspace W5: AI score, Improve with AI)

app.MapFallbackToFile("index.html");
app.Run();
