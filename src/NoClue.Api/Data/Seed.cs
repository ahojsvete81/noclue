using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace NoClue.Api.Data;

/// <summary>
/// Creates the database and loads the company knowledge base from Seed/*.json when it is empty.
/// Files: experts.json, kb-projects.json, kb-documents.json, sections.json (arrays of the entity shapes, camelCase).
/// Missing files are skipped so the app starts before the seed data exists.
/// </summary>
public static class Seed
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    private const string DropAllTables = """
        DECLARE @sql nvarchar(max) = N'';
        SELECT @sql += N'ALTER TABLE ' + QUOTENAME(OBJECT_SCHEMA_NAME(parent_object_id)) + N'.' + QUOTENAME(OBJECT_NAME(parent_object_id))
                     + N' DROP CONSTRAINT ' + QUOTENAME(name) + N';' FROM sys.foreign_keys;
        SELECT @sql += N'DROP TABLE ' + QUOTENAME(SCHEMA_NAME(schema_id)) + N'.' + QUOTENAME(name) + N';' FROM sys.tables;
        EXEC sp_executesql @sql;
        """;

    public static async Task EnsureAsync(NoClueDb db, string contentRoot, bool reset = false)
    {
        // Reset drops the tables, not the database: on Azure SQL a re-created database would land in the
        // default (expensive) tier. EnsureCreated then rebuilds the tables in the empty database.
        if (reset && await db.Database.CanConnectAsync()) await db.Database.ExecuteSqlRawAsync(DropAllTables);
        await db.Database.EnsureCreatedAsync();

        // Each table is seeded on its own when empty, so seed files added later still load on next start.
        var dir = Path.Combine(contentRoot, "Seed");
        if (!await db.SectionConfigs.AnyAsync()) await LoadAsync<SectionConfig>(db, dir, "sections.json", keepIds: true);
        if (!await db.Experts.AnyAsync()) await LoadAsync<Expert>(db, dir, "experts.json", keepIds: true);
        if (!await db.KbProjects.AnyAsync()) await LoadAsync<KbProject>(db, dir, "kb-projects.json", keepIds: true);
        if (!await db.KbDocuments.AnyAsync()) await LoadAsync<KbDocument>(db, dir, "kb-documents.json", keepIds: true);
    }

    private static async Task LoadAsync<T>(NoClueDb db, string dir, string file, bool keepIds) where T : class
    {
        var path = Path.Combine(dir, file);
        if (!File.Exists(path)) return;
        var items = JsonSerializer.Deserialize<List<T>>(await File.ReadAllTextAsync(path), Options) ?? [];
        if (items.Count == 0) return;

        var table = db.Model.FindEntityType(typeof(T))!.GetTableName();
        var hasIdentity = typeof(T).GetProperty("Id")?.PropertyType == typeof(int);
        await using var tx = await db.Database.BeginTransactionAsync();
        if (keepIds && hasIdentity) await db.Database.ExecuteSqlRawAsync($"SET IDENTITY_INSERT [{table}] ON");
        db.Set<T>().AddRange(items);
        await db.SaveChangesAsync();
        if (keepIds && hasIdentity) await db.Database.ExecuteSqlRawAsync($"SET IDENTITY_INSERT [{table}] OFF");
        await tx.CommitAsync();
        db.ChangeTracker.Clear();
    }
}
