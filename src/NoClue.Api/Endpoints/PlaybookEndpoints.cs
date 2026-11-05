using NoClue.Api.Data;

namespace NoClue.Api.Endpoints;

public static class PlaybookEndpoints
{
    public static RouteGroupBuilder MapPlaybookEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/kb/playbooks", (IWebHostEnvironment env) =>
            Playbooks.All(env.ContentRootPath).OrderBy(b => b.Key));

        api.MapGet("/kb/playbooks/{key}", (IWebHostEnvironment env, string key) =>
            Playbooks.Get(env.ContentRootPath, key) is { } book ? Results.Ok(book) : Results.NotFound());

        // Edit a playbook from the UI: body is the whole markdown file (front matter + text).
        api.MapPut("/kb/playbooks/{key}", async (IWebHostEnvironment env, string key, PlaybookUpdate req) =>
        {
            if (key.Contains('/') || key.Contains('\\') || key.Contains("..")) return Results.BadRequest();
            var dir = Playbooks.Folder(env.ContentRootPath);
            Directory.CreateDirectory(dir);
            await File.WriteAllTextAsync(Path.Combine(dir, key + ".md"), req.Markdown ?? "");
            return Results.Ok(Playbooks.Get(env.ContentRootPath, key));
        });

        return api;
    }
}

public record PlaybookUpdate(string? Markdown);
