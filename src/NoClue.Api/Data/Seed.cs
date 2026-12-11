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

    /// <summary>EnsureCreated does not migrate, so columns added after the first run are added here (idempotent).</summary>
    private const string AddNewColumns = """
        IF COL_LENGTH('dbo.Sections', 'AgentState') IS NULL
            ALTER TABLE dbo.Sections ADD AgentState nvarchar(max) NOT NULL CONSTRAINT DF_Sections_AgentState DEFAULT N'idle';
        IF COL_LENGTH('dbo.Sections', 'AgentNote') IS NULL
            ALTER TABLE dbo.Sections ADD AgentNote nvarchar(max) NULL;
        IF COL_LENGTH('dbo.Sections', 'AgentUpdatedAt') IS NULL
            ALTER TABLE dbo.Sections ADD AgentUpdatedAt datetime2 NULL;
        IF COL_LENGTH('dbo.SectionPatches', 'Origin') IS NULL
            ALTER TABLE dbo.SectionPatches ADD Origin nvarchar(max) NOT NULL CONSTRAINT DF_SectionPatches_Origin DEFAULT N'assistant';
        IF COL_LENGTH('dbo.SectionPatches', 'QuestionIds') IS NULL
            ALTER TABLE dbo.SectionPatches ADD QuestionIds nvarchar(max) NOT NULL CONSTRAINT DF_SectionPatches_QuestionIds DEFAULT N'[]';
        IF COL_LENGTH('dbo.Projects', 'RfpBrief') IS NULL
            ALTER TABLE dbo.Projects ADD RfpBrief nvarchar(max) NULL;
        IF COL_LENGTH('dbo.Projects', 'RfpBriefAt') IS NULL
            ALTER TABLE dbo.Projects ADD RfpBriefAt datetime2 NULL;
        IF COL_LENGTH('dbo.Projects', 'OutlineStatus') IS NULL
            ALTER TABLE dbo.Projects ADD OutlineStatus nvarchar(max) NOT NULL CONSTRAINT DF_Projects_OutlineStatus DEFAULT N'none';
        IF COL_LENGTH('dbo.Projects', 'OutlineInstructions') IS NULL
            ALTER TABLE dbo.Projects ADD OutlineInstructions nvarchar(max) NULL;
        IF COL_LENGTH('dbo.Projects', 'PageLimit') IS NULL
            ALTER TABLE dbo.Projects ADD PageLimit int NULL;
        IF COL_LENGTH('dbo.Projects', 'OutlinePlan') IS NULL
            ALTER TABLE dbo.Projects ADD OutlinePlan nvarchar(max) NULL;
        IF COL_LENGTH('dbo.Sections', 'Included') IS NULL
            ALTER TABLE dbo.Sections ADD Included bit NOT NULL CONSTRAINT DF_Sections_Included DEFAULT 1;
        IF COL_LENGTH('dbo.Sections', 'Instructions') IS NULL
            ALTER TABLE dbo.Sections ADD Instructions nvarchar(max) NULL;
        IF COL_LENGTH('dbo.Sections', 'Origin') IS NULL
            ALTER TABLE dbo.Sections ADD Origin nvarchar(max) NOT NULL CONSTRAINT DF_Sections_Origin DEFAULT N'default';
        IF COL_LENGTH('dbo.Sections', 'RfpRef') IS NULL
            ALTER TABLE dbo.Sections ADD RfpRef nvarchar(max) NULL;
        IF COL_LENGTH('dbo.Sections', 'OutlineReason') IS NULL
            ALTER TABLE dbo.Sections ADD OutlineReason nvarchar(max) NULL;
        IF COL_LENGTH('dbo.Sections', 'OutputForm') IS NULL
            ALTER TABLE dbo.Sections ADD OutputForm nvarchar(max) NOT NULL CONSTRAINT DF_Sections_OutputForm DEFAULT N'document';
        IF COL_LENGTH('dbo.Sections', 'BudgetPages') IS NULL
            ALTER TABLE dbo.Sections ADD BudgetPages int NULL;
        IF COL_LENGTH('dbo.Sections', 'BudgetMinutes') IS NULL
            ALTER TABLE dbo.Sections ADD BudgetMinutes int NULL;
        IF COL_LENGTH('dbo.Sections', 'ExtraChecklist') IS NULL
            ALTER TABLE dbo.Sections ADD ExtraChecklist nvarchar(max) NOT NULL CONSTRAINT DF_Sections_ExtraChecklist DEFAULT N'[]';
        IF COL_LENGTH('dbo.SectionConfigs', 'DefaultIncluded') IS NULL
            ALTER TABLE dbo.SectionConfigs ADD DefaultIncluded bit NOT NULL CONSTRAINT DF_SectionConfigs_DefaultIncluded DEFAULT 1;
        IF COL_LENGTH('dbo.SectionConfigs', 'Summary') IS NULL
            ALTER TABLE dbo.SectionConfigs ADD Summary nvarchar(max) NOT NULL CONSTRAINT DF_SectionConfigs_Summary DEFAULT N'';
        IF COL_LENGTH('dbo.Projects', 'TenderType') IS NULL
            ALTER TABLE dbo.Projects ADD TenderType nvarchar(max) NULL;
        IF COL_LENGTH('dbo.Projects', 'TemplateKey') IS NULL
            ALTER TABLE dbo.Projects ADD TemplateKey nvarchar(max) NULL;
        IF COL_LENGTH('dbo.Projects', 'Language') IS NULL
            ALTER TABLE dbo.Projects ADD Language nvarchar(max) NULL;
        IF OBJECT_ID(N'dbo.OutlineTemplates', N'U') IS NULL
            CREATE TABLE dbo.OutlineTemplates (
                [Key] nvarchar(450) NOT NULL CONSTRAINT PK_OutlineTemplates PRIMARY KEY,
                Title nvarchar(max) NOT NULL,
                TenderType nvarchar(max) NOT NULL,
                Description nvarchar(max) NOT NULL,
                Parts nvarchar(max) NOT NULL,
                BuiltIn bit NOT NULL,
                [Order] int NOT NULL,
                SourceProjectId int NULL,
                CreatedBy nvarchar(max) NOT NULL,
                CreatedAt datetime2 NOT NULL);
        IF COL_LENGTH('dbo.KbDocuments', 'SectionKey') IS NULL
            ALTER TABLE dbo.KbDocuments ADD SectionKey nvarchar(max) NULL;
        IF COL_LENGTH('dbo.KbDocuments', 'Language') IS NULL
            ALTER TABLE dbo.KbDocuments ADD Language nvarchar(max) NULL;
        IF COL_LENGTH('dbo.KbDocuments', 'WhyWon') IS NULL
            ALTER TABLE dbo.KbDocuments ADD WhyWon nvarchar(max) NULL;
        IF COL_LENGTH('dbo.KbDocuments', 'Area') IS NULL
            ALTER TABLE dbo.KbDocuments ADD Area nvarchar(max) NULL, Topic nvarchar(max) NULL, Scope nvarchar(max) NULL, AsOf date NULL,
                SourceId int NULL, Source nvarchar(max) NULL, SourceQuote nvarchar(max) NULL;
        IF OBJECT_ID(N'dbo.KbSources', N'U') IS NULL
            CREATE TABLE dbo.KbSources (
                Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_KbSources PRIMARY KEY,
                FileName nvarchar(max) NOT NULL,
                ContentType nvarchar(max) NOT NULL,
                SizeBytes bigint NOT NULL,
                PageCount int NOT NULL,
                Text nvarchar(max) NOT NULL,
                UploadedBy nvarchar(max) NOT NULL,
                CreatedAt datetime2 NOT NULL,
                Status nvarchar(max) NOT NULL,
                Summary nvarchar(max) NOT NULL,
                Error nvarchar(max) NULL,
                ReadAt datetime2 NULL);
        IF OBJECT_ID(N'dbo.KbSuggestions', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.KbSuggestions (
                Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_KbSuggestions PRIMARY KEY,
                SourceId int NOT NULL,
                Kind nvarchar(max) NOT NULL,
                Area nvarchar(max) NOT NULL,
                Topic nvarchar(max) NOT NULL,
                Title nvarchar(max) NOT NULL,
                Content nvarchar(max) NOT NULL,
                Scope nvarchar(max) NOT NULL,
                AsOf date NULL,
                ValidUntil date NULL,
                DocType nvarchar(max) NOT NULL,
                Customer nvarchar(max) NOT NULL,
                Industry nvarchar(max) NOT NULL,
                Year int NULL,
                Technologies nvarchar(max) NOT NULL,
                Outcome nvarchar(max) NOT NULL,
                Quote nvarchar(max) NOT NULL,
                Page int NOT NULL,
                Warning nvarchar(max) NULL,
                Match nvarchar(max) NOT NULL,
                MatchRef nvarchar(max) NULL,
                MatchNote nvarchar(max) NULL,
                MatchReplaces bit NOT NULL,
                Status nvarchar(max) NOT NULL,
                TargetRef nvarchar(max) NULL,
                DecidedBy nvarchar(max) NOT NULL,
                DecidedAt datetime2 NULL,
                CreatedAt datetime2 NOT NULL);
            CREATE INDEX IX_KbSuggestions_SourceId ON dbo.KbSuggestions (SourceId);
        END
        IF OBJECT_ID(N'dbo.SectionReviews', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.SectionReviews (
                Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_SectionReviews PRIMARY KEY,
                SectionId int NOT NULL,
                Author nvarchar(max) NOT NULL,
                Scores nvarchar(max) NOT NULL,
                Verdict nvarchar(max) NULL,
                Comment nvarchar(max) NULL,
                OverriddenGates nvarchar(max) NOT NULL,
                UpdatedAt datetime2 NOT NULL);
            CREATE UNIQUE INDEX IX_SectionReviews_SectionId ON dbo.SectionReviews (SectionId);
        END
        IF OBJECT_ID(N'dbo.SectionRevisions', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.SectionRevisions (
                Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_SectionRevisions PRIMARY KEY,
                SectionId int NOT NULL,
                Version int NOT NULL,
                Content nvarchar(max) NOT NULL,
                CreatedAt datetime2 NOT NULL,
                ActorKind nvarchar(max) NOT NULL,
                Actor nvarchar(max) NOT NULL,
                Origin nvarchar(max) NOT NULL,
                Reason nvarchar(max) NULL,
                PatchId int NULL,
                QuestionIds nvarchar(max) NOT NULL);
            CREATE INDEX IX_SectionRevisions_SectionId_Id ON dbo.SectionRevisions (SectionId, Id);
        END
        IF OBJECT_ID(N'dbo.SectionVisits', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.SectionVisits (
                Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_SectionVisits PRIMARY KEY,
                SectionId int NOT NULL,
                Viewer nvarchar(200) NOT NULL,
                LastSeenAt datetime2 NOT NULL);
            CREATE UNIQUE INDEX IX_SectionVisits_SectionId_Viewer ON dbo.SectionVisits (SectionId, Viewer);
        END
        IF OBJECT_ID(N'dbo.SectionAiScores', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.SectionAiScores (
                Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_SectionAiScores PRIMARY KEY,
                SectionId int NOT NULL,
                Version int NOT NULL,
                CreatedAt datetime2 NOT NULL,
                Overall int NULL,
                PerCriterion nvarchar(max) NOT NULL,
                Findings nvarchar(max) NOT NULL,
                [Trigger] nvarchar(max) NOT NULL,
                Note nvarchar(max) NULL);
            CREATE INDEX IX_SectionAiScores_SectionId_Id ON dbo.SectionAiScores (SectionId, Id);
        END
        IF OBJECT_ID(N'dbo.SectionImproveRounds', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.SectionImproveRounds (
                Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_SectionImproveRounds PRIMARY KEY,
                SectionId int NOT NULL,
                Author nvarchar(max) NOT NULL,
                CreatedAt datetime2 NOT NULL,
                FinishedAt datetime2 NULL,
                Status nvarchar(max) NOT NULL,
                ScoreId int NULL,
                ScoreBefore int NULL,
                ScoreAfter int NULL,
                PatchId int NULL,
                Outcomes nvarchar(max) NOT NULL,
                QuestionIds nvarchar(max) NOT NULL,
                Decisions nvarchar(max) NOT NULL,
                Message nvarchar(max) NULL,
                OpenPoints nvarchar(max) NOT NULL,
                LlmCalls int NOT NULL,
                TokensIn bigint NOT NULL,
                TokensOut bigint NOT NULL);
            CREATE INDEX IX_SectionImproveRounds_SectionId_Id ON dbo.SectionImproveRounds (SectionId, Id);
        END
        """;

    public static async Task EnsureAsync(NoClueDb db, string contentRoot, bool reset = false)
    {
        // Reset drops the tables, not the database: on Azure SQL a re-created database would land in the
        // default (expensive) tier. EnsureCreated then rebuilds the tables in the empty database.
        if (reset && await db.Database.CanConnectAsync()) await db.Database.ExecuteSqlRawAsync(DropAllTables);
        await db.Database.EnsureCreatedAsync();
        await db.Database.ExecuteSqlRawAsync(AddNewColumns);
        await SectionHistory.BackfillAsync(db);   // sections with content but no revision get one (W1 history)

        // Each table is seeded on its own when empty, so seed files added later still load on next start.
        var dir = Path.Combine(contentRoot, "Seed");
        if (!await db.SectionConfigs.AnyAsync()) await LoadAsync<SectionConfig>(db, dir, "sections.json", keepIds: true);
        else await SyncSectionTypesAsync(db, dir);
        await SyncTemplatesAsync(db, dir);
        if (!await db.Experts.AnyAsync()) await LoadAsync<Expert>(db, dir, "experts.json", keepIds: true);
        if (!await db.KbProjects.AnyAsync()) await LoadAsync<KbProject>(db, dir, "kb-projects.json", keepIds: true);
        if (!await db.KbDocuments.AnyAsync()) await LoadAsync<KbDocument>(db, dir, "kb-documents.json", keepIds: true);
        else await SyncWinningSectionsAsync(db, dir);
        if (!await db.Projects.AnyAsync()) await SeedProjectsAsync(db, dir);
    }

    /// <summary>
    /// Section types added to sections.json after the database was created are inserted; for existing types only the
    /// outline fields (order, default flag, summary) follow the seed. Content edited in the app is kept.
    /// </summary>
    private static async Task SyncSectionTypesAsync(NoClueDb db, string dir)
    {
        var path = Path.Combine(dir, "sections.json");
        if (!File.Exists(path)) return;
        var seed = JsonSerializer.Deserialize<List<SectionConfig>>(await File.ReadAllTextAsync(path), Options) ?? [];
        var existing = await db.SectionConfigs.ToListAsync();
        foreach (var c in seed)
        {
            var e = existing.FirstOrDefault(x => x.Key == c.Key);
            if (e is null) { db.SectionConfigs.Add(c); continue; }
            e.Order = c.Order;
            e.DefaultIncluded = c.DefaultIncluded;
            if (string.IsNullOrWhiteSpace(e.Summary)) e.Summary = c.Summary;
        }
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Built-in outline templates (Seed/templates.json) are inserted or updated to follow the seed; templates saved from
    /// projects are never touched.
    /// </summary>
    private static async Task SyncTemplatesAsync(NoClueDb db, string dir)
    {
        var path = Path.Combine(dir, "templates.json");
        if (!File.Exists(path)) return;
        var seed = JsonSerializer.Deserialize<List<OutlineTemplate>>(await File.ReadAllTextAsync(path), Options) ?? [];
        var existing = await db.OutlineTemplates.ToListAsync();
        for (var i = 0; i < seed.Count; i++)
        {
            var t = seed[i];
            var e = existing.FirstOrDefault(x => x.Key == t.Key);
            if (e is null)
            {
                e = new OutlineTemplate { Key = t.Key, CreatedBy = "Proposal Manager" };
                db.OutlineTemplates.Add(e);
            }
            else if (!e.BuiltIn) continue;   // a saved template with the same key wins
            e.Title = t.Title;
            e.TenderType = TenderType.Normalize(t.TenderType) ?? TenderType.Other;
            e.Description = t.Description;
            e.Parts = t.Parts;
            e.BuiltIn = true;
            e.Order = i;
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    /// <summary>
    /// Winning-section examples (DR-05) came after the knowledge base was first loaded: when the database has none,
    /// the seed's examples are added (new ids). Once any exists, the team curates them in the app.
    /// </summary>
    private static async Task SyncWinningSectionsAsync(NoClueDb db, string dir)
    {
        var path = Path.Combine(dir, "kb-documents.json");
        if (!File.Exists(path) || await db.KbDocuments.AnyAsync(d => d.Type == KbDocument.WinningSection)) return;
        var seed = (JsonSerializer.Deserialize<List<KbDocument>>(await File.ReadAllTextAsync(path), Options) ?? [])
            .Where(d => d.Type == KbDocument.WinningSection).ToList();
        if (seed.Count == 0) return;
        foreach (var d in seed) d.Id = 0;
        db.KbDocuments.AddRange(seed);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    private record SeedProject(string? Name, string? Customer, DateOnly? Deadline, string? OwnerName, string? UploadedBy);

    private static readonly Dictionary<string, string> ContentTypes = new()
    {
        [".pdf"] = "application/pdf",
        [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        [".md"] = "text/markdown",
        [".txt"] = "text/plain",
    };

    /// <summary>Seed/projects/*/project.json + the tender files next to it become a ready-to-analyse project (analysis is not started).</summary>
    private static async Task SeedProjectsAsync(NoClueDb db, string seedDir)
    {
        var root = Path.Combine(seedDir, "projects");
        if (!Directory.Exists(root)) return;
        foreach (var folder in Directory.GetDirectories(root).Order())
        {
            var meta = Path.Combine(folder, "project.json");
            if (!File.Exists(meta)) continue;
            var p = JsonSerializer.Deserialize<SeedProject>(await File.ReadAllTextAsync(meta), Options);
            if (p is null || string.IsNullOrWhiteSpace(p.Name)) continue;

            var project = await Endpoints.ProjectEndpoints.CreateProjectAsync(db, new Endpoints.CreateProjectRequest(p.Name, p.Customer, p.Deadline, p.OwnerName));
            foreach (var file in Directory.GetFiles(folder).Order())
            {
                var ext = Path.GetExtension(file).ToLowerInvariant();
                if (!ContentTypes.TryGetValue(ext, out var contentType)) continue;
                try
                {
                    Endpoints.ProjectEndpoints.AddRfpFile(db, project.Id, Path.GetFileName(file), await File.ReadAllBytesAsync(file), contentType, p.UploadedBy ?? p.OwnerName);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Seed: skipped '{file}': {ex.Message}");
                }
            }
            await db.SaveChangesAsync();
        }
        db.ChangeTracker.Clear();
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
