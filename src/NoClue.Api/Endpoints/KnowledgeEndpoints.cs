using Microsoft.EntityFrameworkCore;
using NoClue.Api.Data;

namespace NoClue.Api.Endpoints;

// Core API track. See docs/api.md for the routes to implement.
public static class KnowledgeEndpoints
{
    public static RouteGroupBuilder MapKnowledgeEndpoints(this RouteGroupBuilder api)
    {
        MapCrud<Expert>(api, "/kb/experts");
        MapCrud<KbProject>(api, "/kb/projects");
        MapCrud<KbDocument>(api, "/kb/documents");

        api.MapGet("/kb/sections", async (NoClueDb db) =>
            await db.SectionConfigs.OrderBy(c => c.Order).ToListAsync());

        api.MapPut("/kb/sections/{key}", async (NoClueDb db, string key, SectionConfig body) =>
        {
            var existing = await db.SectionConfigs.FindAsync(key);
            if (existing is null) return Results.NotFound();
            body.Key = key;
            db.Entry(existing).CurrentValues.SetValues(body);
            await db.SaveChangesAsync();
            return Results.Ok(existing);
        });

        return api;
    }

    /// <summary>GET/POST {path}, PUT/DELETE {path}/{id} for an entity with an int Id.</summary>
    private static void MapCrud<T>(RouteGroupBuilder api, string path) where T : class
    {
        var idProp = typeof(T).GetProperty("Id")!;

        api.MapGet(path, async (NoClueDb db) =>
            await db.Set<T>().OrderBy(e => EF.Property<int>(e, "Id")).ToListAsync());

        api.MapPost(path, async (NoClueDb db, T body) =>
        {
            idProp.SetValue(body, 0);
            db.Set<T>().Add(body);
            await db.SaveChangesAsync();
            return Results.Created($"/api{path}/{idProp.GetValue(body)}", body);
        });

        api.MapPut(path + "/{id:int}", async (NoClueDb db, int id, T body) =>
        {
            var existing = await db.Set<T>().FindAsync(id);
            if (existing is null) return Results.NotFound();
            idProp.SetValue(body, id);
            db.Entry(existing).CurrentValues.SetValues(body);
            await db.SaveChangesAsync();
            return Results.Ok(existing);
        });

        api.MapDelete(path + "/{id:int}", async (NoClueDb db, int id) =>
        {
            var existing = await db.Set<T>().FindAsync(id);
            if (existing is null) return Results.NotFound();
            db.Set<T>().Remove(existing);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
    }
}
