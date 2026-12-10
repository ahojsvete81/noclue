using NoClue.Api.Data;

namespace NoClue.Api.Endpoints;

// View shapes from docs/api.md (serialized camelCase).

public record FileSummary(int Id, int ProjectId, int? SectionId, string Kind, string FileName, string ContentType,
    long SizeBytes, int PageCount, int TextLength, string UploadedBy, DateTime CreatedAt);

public record ProjectDetail(Project Project, List<FileSummary> Files, List<Section> Sections, List<TaskItem> Tasks);

public record SectionDetail(Section Section, SectionConfig? Config, Expert? Owner, List<Expert> Backups,
    List<SectionPatch> Patches, List<ChatMessage> Messages, List<FileSummary> Materials);

public record TaskView(TaskItem Task, string ProjectName, string SectionTitle, string ExpertName);

// Request bodies
/// <param name="TemplateKey">Outline template to start from (GET /outline-templates); null = generic default, the outline agent then picks the template for the tender type.</param>
/// <param name="Language">Proposal output language (English | German | Czech); null = auto-detect from RFP.</param>
public record CreateProjectRequest(string? Name, string? Customer, DateOnly? Deadline, string? OwnerName, string? TemplateKey = null, string? Language = null);
public record LanguageRequest(string? Language);
public record ContentRequest(string? Content, string? Author, bool? EnforceOwner = null);
public record AuthorRequest(string? Author);
public record AnswerRequest(string? Answer, string? Author);
public record AssignRequest(int? ExpertId);

public static class Core
{
    public static IQueryable<FileSummary> Summaries(this IQueryable<ProjectFile> files) =>
        files.Select(f => new FileSummary(f.Id, f.ProjectId, f.SectionId, f.Kind, f.FileName, f.ContentType,
            f.SizeBytes, f.PageCount, f.Text.Length, f.UploadedBy, f.CreatedAt));

    public static FileSummary ToSummary(this ProjectFile f) =>
        new(f.Id, f.ProjectId, f.SectionId, f.Kind, f.FileName, f.ContentType, f.SizeBytes, f.PageCount,
            f.Text.Length, f.UploadedBy, f.CreatedAt);

    /// <summary>Adds an info event; saved with the next SaveChanges.</summary>
    public static void Log(this NoClueDb db, int projectId, int? sectionId, string message) =>
        db.AgentEvents.Add(new AgentEvent { ProjectId = projectId, SectionId = sectionId, Kind = "info", Message = message });

    public static string Who(string? author) => string.IsNullOrWhiteSpace(author) ? "Someone" : author.Trim();

    public static void Touch(this Section s)
    {
        Readiness.Apply(s);
        s.UpdatedAt = DateTime.UtcNow;
    }
}
