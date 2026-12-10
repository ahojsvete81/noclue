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
            if (!ProposalLanguage.IsValidOrEmpty(req.Language))
                return Results.BadRequest(new { message = $"Unsupported proposal language '{req.Language}'. Use English, German, Czech, or empty for auto." });
            if (!string.IsNullOrWhiteSpace(req.TemplateKey) && !await db.OutlineTemplates.AnyAsync(t => t.Key == req.TemplateKey.Trim()))
                return Results.BadRequest(new { message = $"Unknown outline template '{req.TemplateKey}'." });
            var project = await CreateProjectAsync(db, req);
            return Results.Ok(project);
        });

        api.MapPut("/projects/{id:int}/language", async (NoClueDb db, int id, LanguageRequest req) =>
        {
            if (!ProposalLanguage.IsValidOrEmpty(req.Language))
                return Results.BadRequest(new { message = $"Unsupported proposal language '{req.Language}'. Use English, German, Czech, or empty for auto." });
            var project = await db.Projects.FindAsync(id);
            if (project is null) return Results.NotFound();
            project.Language = ProposalLanguage.Normalize(req.Language);
            db.Log(id, null, $"Proposal language set to {project.Language ?? "auto (from RFP)"}");
            await db.SaveChangesAsync();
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
            await db.SectionReviews.Where(r => sectionIds.Contains(r.SectionId)).ExecuteDeleteAsync();
            await db.SectionRevisions.Where(r => sectionIds.Contains(r.SectionId)).ExecuteDeleteAsync();
            await db.SectionVisits.Where(v => sectionIds.Contains(v.SectionId)).ExecuteDeleteAsync();
            await db.SectionAiScores.Where(x => sectionIds.Contains(x.SectionId)).ExecuteDeleteAsync();
            await db.SectionImproveRounds.Where(x => sectionIds.Contains(x.SectionId)).ExecuteDeleteAsync();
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
            var bytes = DocxExport.Build(project, await ExportSectionsAsync(db, id, OutputForm.Document));
            return Results.File(bytes, DocxExport.ContentType, $"{FileStem(project)}.docx");
        });

        api.MapGet("/projects/{id:int}/export.pptx", async (NoClueDb db, int id) =>
        {
            var project = await db.Projects.FindAsync(id);
            if (project is null) return Results.NotFound();
            var bytes = PptxExport.Build(project, await ExportSectionsAsync(db, id, OutputForm.Slides));
            return Results.File(bytes, PptxExport.ContentType, $"{FileStem(project)}.pptx");
        });

        return api;
    }

    /// <summary>Included sections of the given output form, in outline order; all included ones when none has that form.</summary>
    private static async Task<List<Section>> ExportSectionsAsync(NoClueDb db, int projectId, string form)
    {
        var included = await db.Sections.Where(s => s.ProjectId == projectId && s.Included).OrderBy(s => s.Order).ThenBy(s => s.Id).ToListAsync();
        var ofForm = included.Where(s => s.OutputForm == form).ToList();
        return ofForm.Count > 0 ? ofForm : included;
    }

    private static string FileStem(Project project) => string.Concat((project.Name.Length > 0 ? project.Name : "proposal")
        .Select(ch => Path.GetInvalidFileNameChars().Contains(ch) || ch == '"' ? '_' : ch));

    /// <summary>Creates a project with one Section per standard SectionConfig (checklist items Missing), from the outline template when one is given, and logs it. Shared by POST /projects and the seed.</summary>
    internal static async Task<Project> CreateProjectAsync(NoClueDb db, CreateProjectRequest req)
    {
        var project = new Project
        {
            Name = req.Name!.Trim(),
            Customer = req.Customer?.Trim() ?? "",
            Deadline = req.Deadline,
            OwnerName = req.OwnerName?.Trim() ?? "",
            Language = ProposalLanguage.Normalize(req.Language),
        };
        var template = string.IsNullOrWhiteSpace(req.TemplateKey) ? null
            : await db.OutlineTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Key == req.TemplateKey.Trim());
        if (template is not null)
        {
            project.TemplateKey = template.Key;
            project.TenderType = template.TenderType;
        }
        db.Projects.Add(project);
        await db.SaveChangesAsync();

        // Every standard type gets a section. With a template its parts are included (titles, forms, instructions,
        // budgets, checklist items); otherwise the generic default (types marked defaultIncluded). The outline step
        // (propose from the RFP, then confirm) changes which ones are included.
        var configs = await db.SectionConfigs.OrderBy(c => c.Order).ToListAsync();
        var sections = template is not null
            ? Templates.SectionsFor(project.Id, configs, template)
            : configs.Where(c => c.Key != Outline.CustomKey)
                .Select(c => Outline.NewSection(c, project.Id, c.DefaultIncluded, SectionOrigin.Default)).ToList();
        Outline.Renumber(sections);
        db.Sections.AddRange(sections);
        db.Log(project.Id, null, $"{Core.Who(req.OwnerName)} created project '{project.Name}' " +
            (template is not null ? $"from the outline template '{template.Title}'" : "with the default outline") + $" ({sections.Count(s => s.Included)} sections)");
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
