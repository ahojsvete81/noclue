using Microsoft.Data.SqlClient;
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

// The serverless database sleeps after an hour without use and takes up to a minute to resume. Setup runs in the
// background and retries, so a restart while the database sleeps still serves the web app and its waiting screen.
_ = Task.Run(async () =>
{
    for (var attempt = 1; ; attempt++)
    {
        try
        {
            using var scope = app.Services.CreateScope();
            await Seed.EnsureAsync(scope.ServiceProvider.GetRequiredService<NoClueDb>(), app.Environment.ContentRootPath);
            return;
        }
        catch (Exception ex) when (attempt < 20)
        {
            app.Logger.LogWarning("Database setup attempt {Attempt} failed, retrying in 15 s: {Message}", attempt, ex.Message);
            await Task.Delay(TimeSpan.FromSeconds(15));
        }
        catch (Exception ex)
        {
            app.Logger.LogError(ex, "Database setup failed after {Attempt} attempts", attempt);
            return;
        }
    }
});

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
// Quick database check for the waiting screen (web/public/db-wait.js). Its own unpooled connection with a short timeout
// and no connect retries, so a sleeping database answers 503 within seconds instead of holding the call while it
// resumes. Anonymous, so the waiting screen also works before sign-in; it tells only whether the database is up.
api.MapGet("/health/db", async (IConfiguration config) =>
{
    var cs = new SqlConnectionStringBuilder(config.GetConnectionString("Db")) { ConnectTimeout = 5, ConnectRetryCount = 0, Pooling = false };
    try
    {
        await using var conn = new SqlConnection(cs.ConnectionString);
        await conn.OpenAsync();
        return Results.Ok(new { db = "up" });
    }
    catch (Exception)
    {
        return Results.Json(new { db = "down" }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}).AllowAnonymous();
api.MapPost("/admin/reset", async (NoClueDb db, IWebHostEnvironment env) =>
{
    await Seed.EnsureAsync(db, env.ContentRootPath, reset: true);
    return Results.Ok(new { reset = true });
});

api.MapProjectEndpoints();    // Endpoints/ProjectEndpoints.cs   (core API track)
api.MapSectionEndpoints();    // Endpoints/SectionEndpoints.cs   (core API track)
api.MapHistoryEndpoints();    // Endpoints/HistoryEndpoints.cs   (workspace W1: history, visits, changes)
api.MapKnowledgeEndpoints();  // Endpoints/KnowledgeEndpoints.cs (core API track)
api.MapKbIngestEndpoints();   // Endpoints/KbIngestEndpoints.cs (upload a document, AI suggests entries, a person approves)
api.MapPlaybookEndpoints();   // Endpoints/PlaybookEndpoints.cs  (section playbooks, Playbooks/*.md)
api.MapAgentEndpoints();      // Agents/AgentEndpoints.cs        (agents track)
api.MapEvalEndpoints();       // Eval/EvalEndpoints.cs           (evaluation loop)
api.MapWorkspaceEndpoints();  // Endpoints/WorkspaceEndpoints.cs (section workspace W2: expectations, gates, review)
api.MapScoreEndpoints();      // Endpoints/ScoreEndpoints.cs     (section workspace W5: AI score, Improve with AI)

app.MapFallbackToFile("index.html");
app.Run();
