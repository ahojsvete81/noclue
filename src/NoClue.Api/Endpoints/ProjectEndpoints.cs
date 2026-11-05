using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NoClue.Api.Data;
using NoClue.Api.Documents;

namespace NoClue.Api.Endpoints;

// Core API track. See docs/api.md for the routes to implement.
public static class ProjectEndpoints
{
    public static RouteGroupBuilder MapProjectEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/projects", async (NoClueDb db) =>
            await db.Projects.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id).ToListAsync());

        api.MapPost("/projects", async (NoClueDb db, CreateProjectRequest req) =>
        {
            if (string.IsNullOrWhiteSpace(req.Name)) return Results.BadRequest(new { message = "Name is required." });
            var project = await CreateProjectAsync(db, req);
            return Results.Ok(project);
        });

        api.MapGet("/projects/{id:int}", async (NoClueDb db, int id) =>
        {
            var project = await db.Projects.FindAsync(id);
            if (project is null) return Results.NotFound();
            var files = await db.ProjectFiles.Where(f => f.ProjectId == id).OrderBy(f => f.Id).Summaries().ToListAsync();
            var sections = await db.Sections.Where(s => s.ProjectId == id).OrderBy(s => s.Order).ThenBy(s => s.Id).ToListAsync();
            var tasks = await db.Tasks.Where(t => t.ProjectId == id).OrderBy(t => t.Id).ToListAsync();
            return Results.Ok(new ProjectDetail(project, files, sections, tasks));
        });

        api.MapDelete("/projects/{id:int}", async (NoClueDb db, int id) =>
        {
            var project = await db.Projects.FindAsync(id);
            if (project is null) return Results.NotFound();
            var sectionIds = db.Sections.Where(s => s.ProjectId == id).Select(s => s.Id);
            await db.SectionPatches.Where(p => sectionIds.Contains(p.SectionId)).ExecuteDeleteAsync();
            await db.ChatMessages.Where(m => sectionIds.Contains(m.SectionId)).ExecuteDeleteAsync();
            await db.Sections.Where(s => s.ProjectId == id).ExecuteDeleteAsync();
            await db.ProjectFiles.Where(f => f.ProjectId == id).ExecuteDeleteAsync();
            await db.Tasks.Where(t => t.ProjectId == id).ExecuteDeleteAsync();
            await db.AgentEvents.Where(e => e.ProjectId == id).ExecuteDeleteAsync();
            await db.Projects.Where(p => p.Id == id).ExecuteDeleteAsync();
            return Results.NoContent();
        });

        api.MapPost("/projects/{id:int}/files", async (NoClueDb db, int id, IFormFile file, [FromForm] string? uploadedBy) =>
        {
            var project = await db.Projects.FindAsync(id);
            if (project is null) return Results.NotFound();
            var (entity, error) = await ReadUploadAsync(file, uploadedBy);
            if (entity is null) return Results.BadRequest(new { message = error });
            entity.ProjectId = id;
            entity.Kind = "rfp";
            db.ProjectFiles.Add(entity);
            db.Log(id, null, $"{Core.Who(uploadedBy)} uploaded RFP '{entity.FileName}'"
                + (entity.PageCount > 0 ? $" ({entity.PageCount} pages)" : "") + $", {entity.Text.Length} characters of text");
            await db.SaveChangesAsync();
            return Results.Ok(entity.ToSummary());
        }).DisableAntiforgery();

        api.MapDelete("/projects/{id:int}/files/{fileId:int}", async (NoClueDb db, int id, int fileId) =>
        {
            var file = await db.ProjectFiles.FirstOrDefaultAsync(f => f.Id == fileId && f.ProjectId == id);
            if (file is null) return Results.NotFound();
            db.ProjectFiles.Remove(file);
            db.Log(id, file.SectionId, $"File '{file.FileName}' removed");
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        api.MapGet("/projects/{id:int}/events", async (NoClueDb db, int id, long? after) =>
        {
            var from = after ?? 0;
            return await db.AgentEvents.Where(e => e.ProjectId == id && e.Id > from)
                .OrderBy(e => e.Id).Take(200).ToListAsync();
        });

        api.MapGet("/projects/{id:int}/export.docx", async (NoClueDb db, int id) =>
        {
            var project = await db.Projects.FindAsync(id);
            if (project is null) return Results.NotFound();
            var sections = await db.Sections.Where(s => s.ProjectId == id).OrderBy(s => s.Order).ThenBy(s => s.Id).ToListAsync();
            var bytes = DocxExport.Build(project, sections);
            var name = string.Concat((project.Name.Length > 0 ? project.Name : "proposal")
                .Select(ch => Path.GetInvalidFileNameChars().Contains(ch) || ch == '"' ? '_' : ch));
            return Results.File(bytes, DocxExport.ContentType, $"{name}.docx");
        });

        return api;
    }

    /// <summary>Creates a project with one Section per SectionConfig (checklist items Missing) and logs it. Shared by POST /projects and the seed.</summary>
    internal static async Task<Project> CreateProjectAsync(NoClueDb db, CreateProjectRequest req)
    {
        var project = new Project
        {
            Name = req.Name!.Trim(),
            Customer = req.Customer?.Trim() ?? "",
            Deadline = req.Deadline,
            OwnerName = req.OwnerName?.Trim() ?? "",
        };
        db.Projects.Add(project);
        await db.SaveChangesAsync();

        var configs = await db.SectionConfigs.OrderBy(c => c.Order).ToListAsync();
        foreach (var c in configs)
        {
            db.Sections.Add(new Section
            {
                ProjectId = project.Id,
                ConfigKey = c.Key,
                Number = c.Number,
                Order = c.Order,
                Title = c.Title,
                FillMode = c.FillMode,
                Status = SectionStatus.Pending,
                Version = 1,
                ReadinessPct = 0,
                Items = c.Checklist.Select(i => new SectionItem
                {
                    Key = i.Key, Text = i.Text, Weight = i.Weight, State = ItemState.Missing,
                }).ToList(),
            });
        }
        db.Log(project.Id, null, $"{Core.Who(req.OwnerName)} created project '{project.Name}' with {configs.Count} sections");
        await db.SaveChangesAsync();
        return project;
    }

    /// <summary>Adds an RFP file (text extracted like an upload) to a project and logs it. Does not save.</summary>
    internal static ProjectFile AddRfpFile(NoClueDb db, int projectId, string fileName, byte[] bytes, string contentType, string? uploadedBy)
    {
        var extracted = TextExtract.Extract(bytes, fileName, contentType);
        var entity = new ProjectFile
        {
            ProjectId = projectId,
            Kind = "rfp",
            FileName = Path.GetFileName(fileName),
            ContentType = contentType,
            SizeBytes = bytes.LongLength,
            PageCount = extracted.PageCount,
            Text = extracted.Text,
            UploadedBy = uploadedBy?.Trim() ?? "",
        };
        db.ProjectFiles.Add(entity);
        db.Log(projectId, null, $"{Core.Who(uploadedBy)} uploaded RFP '{entity.FileName}'"
            + (entity.PageCount > 0 ? $" ({entity.PageCount} pages)" : "") + $", {entity.Text.Length} characters of text");
        return entity;
    }

    /// <summary>Reads an uploaded file into a ProjectFile with extracted text (ProjectId / Kind / SectionId set by the caller).</summary>
    internal static async Task<(ProjectFile? File, string? Error)> ReadUploadAsync(IFormFile? file, string? uploadedBy)
    {
        if (file is null || file.Length == 0) return (null, "No file uploaded (form field 'file').");
        using var ms = new MemoryStream();
        await file.CopyToAsync(ms);
        var bytes = ms.ToArray();
        TextExtract.Result extracted;
        try
        {
            extracted = TextExtract.Extract(bytes, file.FileName, file.ContentType);
        }
        catch (NotSupportedException ex)
        {
            return (null, ex.Message);
        }
        catch (Exception ex)
        {
            return (null, $"Could not read '{file.FileName}': {ex.Message}");
        }
        return (new ProjectFile
        {
            FileName = Path.GetFileName(file.FileName),
            ContentType = string.IsNullOrEmpty(file.ContentType) ? "application/octet-stream" : file.ContentType,
            SizeBytes = bytes.LongLength,
            PageCount = extracted.PageCount,
            Text = extracted.Text,
            UploadedBy = uploadedBy?.Trim() ?? "",
        }, null);
    }
}
