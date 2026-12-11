using Microsoft.EntityFrameworkCore;

namespace NoClue.Api.Data;

public class NoClueDb(DbContextOptions<NoClueDb> options) : DbContext(options)
{
    public DbSet<Expert> Experts => Set<Expert>();
    public DbSet<KbProject> KbProjects => Set<KbProject>();
    public DbSet<KbDocument> KbDocuments => Set<KbDocument>();
    public DbSet<SectionConfig> SectionConfigs => Set<SectionConfig>();
    public DbSet<OutlineTemplate> OutlineTemplates => Set<OutlineTemplate>();
    public DbSet<KbSource> KbSources => Set<KbSource>();
    public DbSet<KbSuggestion> KbSuggestions => Set<KbSuggestion>();

    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectFile> ProjectFiles => Set<ProjectFile>();
    public DbSet<Section> Sections => Set<Section>();
    public DbSet<SectionPatch> SectionPatches => Set<SectionPatch>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<TaskItem> Tasks => Set<TaskItem>();
    public DbSet<AgentEvent> AgentEvents => Set<AgentEvent>();
    public DbSet<SectionReview> SectionReviews => Set<SectionReview>();
    public DbSet<SectionRevision> SectionRevisions => Set<SectionRevision>();
    public DbSet<SectionVisit> SectionVisits => Set<SectionVisit>();
    public DbSet<SectionAiScore> SectionAiScores => Set<SectionAiScore>();
    public DbSet<SectionImproveRound> SectionImproveRounds => Set<SectionImproveRound>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Expert>(e =>
        {
            e.Property(x => x.Languages).AsJson();
            e.Property(x => x.Skills).AsJson();
        });
        b.Entity<KbProject>(e =>
        {
            e.Property(x => x.Technologies).AsJson();
            e.Property(x => x.ExpertIds).AsJson();
        });
        b.Entity<KbDocument>(e => e.Property(x => x.Tags).AsJson());
        b.Entity<KbSuggestion>(e =>
        {
            e.HasIndex(x => x.SourceId);
            e.Property(x => x.Technologies).AsJson();
        });
        b.Entity<SectionConfig>(e =>
        {
            e.HasKey(x => x.Key);
            e.Property(x => x.RequiredSkills).AsJson();
            e.Property(x => x.KnowledgeTags).AsJson();
            e.Property(x => x.Checklist).AsJson();
            e.Property(x => x.DependsOn).AsJson();
        });

        b.Entity<OutlineTemplate>(e =>
        {
            e.HasKey(x => x.Key);
            e.Property(x => x.Parts).AsJson();
        });

        b.Entity<ProjectFile>(e => e.HasIndex(x => x.ProjectId));
        b.Entity<Section>(e =>
        {
            e.HasIndex(x => x.ProjectId);
            e.Property(x => x.BackupExpertIds).AsJson();
            e.Property(x => x.Items).AsJson();
            e.Property(x => x.Questions).AsJson();
            e.Property(x => x.ExtraChecklist).AsJson();
        });
        b.Entity<SectionPatch>(e =>
        {
            e.HasIndex(x => x.SectionId);
            e.Property(x => x.ItemUpdates).AsJson();
            e.Property(x => x.QuestionIds).AsJson();
        });
        b.Entity<ChatMessage>(e => e.HasIndex(x => x.SectionId));
        b.Entity<TaskItem>(e => e.HasIndex(x => x.ProjectId));
        b.Entity<AgentEvent>(e => e.HasIndex(x => new { x.ProjectId, x.Id }));
        b.Entity<SectionReview>(e =>
        {
            e.HasIndex(x => x.SectionId).IsUnique();
            e.Property(x => x.Scores).AsJson();
            e.Property(x => x.OverriddenGates).AsJson();
        });
        b.Entity<SectionRevision>(e =>
        {
            e.HasIndex(x => new { x.SectionId, x.Id });
            e.Property(x => x.QuestionIds).AsJson();
        });
        b.Entity<SectionVisit>(e =>
        {
            e.Property(x => x.Viewer).HasMaxLength(200);
            e.HasIndex(x => new { x.SectionId, x.Viewer }).IsUnique();
        });
        b.Entity<SectionAiScore>(e =>
        {
            e.HasIndex(x => new { x.SectionId, x.Id });
            e.Property(x => x.PerCriterion).AsJson();
            e.Property(x => x.Findings).AsJson();
        });
        b.Entity<SectionImproveRound>(e =>
        {
            e.HasIndex(x => new { x.SectionId, x.Id });
            e.Property(x => x.Outcomes).AsJson();
            e.Property(x => x.QuestionIds).AsJson();
            e.Property(x => x.Decisions).AsJson();
            e.Property(x => x.OpenPoints).AsJson();
        });
    }
}
