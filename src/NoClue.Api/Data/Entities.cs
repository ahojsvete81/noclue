namespace NoClue.Api.Data;

// Shared domain model. Owned by the integrator; agents must not change these shapes without saying so.
// Entities have no navigation properties, so they serialize straight to JSON (camelCase) for the web app.
// Nested lists are stored as JSON columns (see JsonColumn.cs).

public static class ItemState
{
    public const string Missing = "missing";   // nothing to write from; a question is raised
    public const string Drafted = "drafted";   // written by the agent without a source, unverified
    public const string Sourced = "sourced";   // backed by a cited source (RFP, knowledge base, uploaded material)
    public const string Approved = "approved"; // confirmed by the expert
}

public static class FillMode
{
    public const string Generated = "generated";     // agent writes, owner approves
    public const string Contributed = "contributed"; // expert is the author, agent helps
    public const string Computed = "computed";       // built from data (team, pricing), owner approves
}

public static class SectionStatus
{
    public const string Pending = "pending";
    public const string Drafting = "drafting";
    public const string NeedsExpert = "needs_expert";
    public const string ReadyForReview = "ready_for_review";
    public const string Approved = "approved";
    public const string Failed = "failed";
}

public static class ProjectStatus
{
    public const string New = "new";
    public const string Analyzing = "analyzing";
    public const string Analyzed = "analyzed";
    public const string Failed = "failed";
}

// ---------- Company knowledge base (on in every project) ----------

public class Expert
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Role { get; set; } = "";          // e.g. "project_manager", "solution_architect", "legal_counsel"
    public string RoleTitle { get; set; } = "";     // human label, e.g. "Project manager"
    public string Team { get; set; } = "";
    public string Location { get; set; } = "";
    public string Email { get; set; } = "";
    public List<string> Languages { get; set; } = [];
    public List<ExpertSkill> Skills { get; set; } = [];
    public int AllocationPct { get; set; }          // how busy right now, 0-100
    public DateOnly? AvailableFrom { get; set; }
    public string Bio { get; set; } = "";
}

public class ExpertSkill
{
    public string Skill { get; set; } = "";         // e.g. "delivery.planning"
    public int Level { get; set; }                  // 1-3
}

public class KbProject
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Customer { get; set; } = "";
    public string Industry { get; set; } = "";
    public int Year { get; set; }
    public string Summary { get; set; } = "";
    public List<string> Technologies { get; set; } = [];
    public List<int> ExpertIds { get; set; } = [];
    public string Outcome { get; set; } = "";
    public bool ReferenceApproved { get; set; }     // may be quoted as a reference
}

public class KbDocument
{
    public int Id { get; set; }
    public string Type { get; set; } = "";          // reference | terms | certificate | method | company_profile | rate_card | template | cv | fact | winning-section
    public string Title { get; set; } = "";
    public string Content { get; set; } = "";       // plain text / markdown
    public List<string> Tags { get; set; } = [];
    public DateOnly? ValidUntil { get; set; }
    public bool Approved { get; set; } = true;
    public string Owner { get; set; } = "";
    // winning-section only (DR-05): a section of a proposal we won, a pattern for structure and tone, never a fact source
    public string? SectionKey { get; set; }         // section type key, e.g. "executive-summary"
    public string? Language { get; set; }           // en | de | cs | sk | pl
    public string? WhyWon { get; set; }             // short note why it won
    // set for entries approved from an uploaded source (Data/KbIngest.cs); null for older entries
    public string? Area { get; set; }               // KbAreas key, e.g. "numbers"
    public string? Topic { get; set; }              // KbAreas topic key, e.g. "turnover"
    public string? Scope { get; set; }              // the company the entry is about, e.g. "IPS s.r.o."
    public DateOnly? AsOf { get; set; }             // the date the statement was true
    public int? SourceId { get; set; }              // KbSource it was read from
    public string? Source { get; set; }             // "Annual report 2025.pdf p.4"
    public string? SourceQuote { get; set; }        // the verbatim excerpt that proves it

    public const string WinningSection = "winning-section";
    public const string Fact = "fact";
}

/// <summary>One section of the proposal template, configured in the knowledge base.</summary>
public class SectionConfig
{
    public string Key { get; set; } = "";           // PK, e.g. "solution"
    public string Number { get; set; } = "";        // "–", "1", ... "10"
    public int Order { get; set; }
    public string Title { get; set; } = "";
    public string Content { get; set; } = "";       // what the section must contain
    public string SourceInProcess { get; set; } = "";
    public string FilledBy { get; set; } = "";
    public string FillMode { get; set; } = Data.FillMode.Generated;
    public string OwnerRole { get; set; } = "";     // matches Expert.Role
    public List<string> RequiredSkills { get; set; } = [];
    public List<string> KnowledgeTags { get; set; } = [];  // which KB documents/projects are relevant
    public List<ChecklistItem> Checklist { get; set; } = [];
    public List<string> DependsOn { get; set; } = [];      // section keys drafted before this one
    /// <summary>Part of the generic default outline (used when nothing better is known about the RFP).</summary>
    public bool DefaultIncluded { get; set; } = true;
    /// <summary>One sentence for the outline UI: what this type of section is for.</summary>
    public string Summary { get; set; } = "";
}

public class ChecklistItem
{
    public string Key { get; set; } = "";
    public string Text { get; set; } = "";
    public int Weight { get; set; } = 1;
}

// ---------- Project ----------

public class Project
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Customer { get; set; } = "";
    public DateOnly? Deadline { get; set; }
    public string OwnerName { get; set; } = "";
    public string Status { get; set; } = ProjectStatus.New;
    public string? Error { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? AnalyzedAt { get; set; }
    /// <summary>Structured reading of the RFP (JSON of <c>Agents.RfpBrief</c>), built once per analysis and shared by all sections.</summary>
    public string? RfpBrief { get; set; }
    public DateTime? RfpBriefAt { get; set; }
    /// <summary>none | planning | proposed | confirmed (see <see cref="Data.OutlineStatus"/>).</summary>
    public string OutlineStatus { get; set; } = Data.OutlineStatus.None;
    /// <summary>Free-text instructions of the bid manager for the outline ("indicative offer, max 10 pages").</summary>
    public string? OutlineInstructions { get; set; }
    /// <summary>Page limit of the written proposal (from the RFP via the outline agent, or set by the bid manager).</summary>
    public int? PageLimit { get; set; }
    /// <summary>JSON of <c>Agents.OutlinePlan</c>: what the RFP asks to be submitted and which section covers it.</summary>
    public string? OutlinePlan { get; set; }
    /// <summary>Kind of tender (<see cref="Data.TenderType"/>): chosen with a template or classified by the outline agent.</summary>
    public string? TenderType { get; set; }
    /// <summary>Outline template the bid manager chose (<see cref="OutlineTemplate.Key"/>); null = the outline agent picks one for the tender type.</summary>
    public string? TemplateKey { get; set; }
    /// <summary>Explicit output language for the proposal (English | German | Czech); null = auto-detect from the RFP.</summary>
    public string? Language { get; set; }
}

public static class ProposalLanguage
{
    public const string English = "English";
    public const string German = "German";
    public const string Czech = "Czech";

    public static readonly string[] Supported = [English, German, Czech];

    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return value.Trim().ToLowerInvariant() switch
        {
            "auto" => null,
            "en" or "english" => English,
            "de" or "german" or "deutsch" => German,
            "cs" or "cz" or "czech" or "čeština" or "cestina" => Czech,
            _ => null,
        };
    }

    public static bool IsValidOrEmpty(string? value)
        => string.IsNullOrWhiteSpace(value) || value.Trim().Equals("auto", StringComparison.OrdinalIgnoreCase) || Normalize(value) is not null;
}

public static class TenderType
{
    public const string FormalRfp = "formal-rfp";                    // formal (public) RFP: prescribed documents, forms, criteria
    public const string InvitationWorkshop = "invitation-workshop";  // private invitation, presented in a workshop / pitch
    public const string Rfi = "rfi";                                 // prequalification / request for information
    public const string Framework = "framework";                     // framework agreement: rate card, call-off process, capacity
    public const string Other = "other";

    public static readonly string[] All = [FormalRfp, InvitationWorkshop, Rfi, Framework, Other];

    public static string Label(string? t) => t switch
    {
        FormalRfp => "Formal public RFP",
        InvitationWorkshop => "Private invitation with workshop",
        Rfi => "Prequalification / RFI",
        Framework => "Framework agreement",
        _ => "Other",
    };

    public static string? Normalize(string? t)
    {
        var v = t?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(v)) return null;
        return All.FirstOrDefault(x => x == v) ?? v switch
        {
            "rfp" or "public-rfp" or "formal" or "public" => FormalRfp,
            "workshop" or "invitation" or "private-invitation" => InvitationWorkshop,
            "prequalification" or "request-for-information" => Rfi,
            "framework-agreement" => Framework,
            _ => Other,
        };
    }
}

/// <summary>
/// A saved outline for a kind of tender: the base layer of an outline proposal (below what the RFP prescribes and the
/// bid manager's choices, above the generic default). Built-in ones come from Seed/templates.json; others are saved
/// from a project. See .appdoc/outline/README.md.
/// </summary>
public class OutlineTemplate
{
    public string Key { get; set; } = "";           // PK, e.g. "formal-rfp" or "saved-<slug>"
    public string Title { get; set; } = "";
    public string TenderType { get; set; } = Data.TenderType.Other;
    public string Description { get; set; } = "";
    public List<TemplatePart> Parts { get; set; } = [];
    public bool BuiltIn { get; set; }               // seeded, follows Seed/templates.json, cannot be deleted
    public int Order { get; set; }
    public int? SourceProjectId { get; set; }       // project it was saved from
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>One part of a template, in outline order.</summary>
public class TemplatePart
{
    public string Type { get; set; } = "";          // SectionConfig.Key ("custom" needs instructions)
    public string Title { get; set; } = "";
    public string Form { get; set; } = OutputForm.Document;
    public string? Instructions { get; set; }
    public int? Pages { get; set; }
    public int? Minutes { get; set; }
    /// <summary>Client-specific checklist texts typical for this kind of tender; a leading "!" means weight 2.</summary>
    public List<string> Checklist { get; set; } = [];
}

public static class OutlineStatus
{
    public const string None = "none";             // never configured: the default outline applies
    public const string Planning = "planning";     // the outline agent is working
    public const string Proposed = "proposed";     // proposed from the RFP, waiting for the bid manager
    public const string Confirmed = "confirmed";   // confirmed; only included sections are drafted
}

public static class OutputForm
{
    public const string Document = "document";   // chapter of the written proposal (docx)
    public const string Slides = "slides";       // slides of a presentation / workshop (pptx)
    public static string Normalize(string? v) => v?.Trim().ToLowerInvariant() is "slides" or "slide" or "presentation" ? Slides : Document;
}

public static class SectionOrigin
{
    public const string Default = "default";   // generic default outline
    public const string Template = "template"; // from the outline template chosen at project creation
    public const string Rfp = "rfp";           // proposed by the outline agent from the RFP
    public const string User = "user";         // added or changed by a person
}

public class ProjectFile
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public int? SectionId { get; set; }             // set for material uploaded in a section workspace
    public string Kind { get; set; } = "rfp";       // rfp | material
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long SizeBytes { get; set; }
    public int PageCount { get; set; }
    public string Text { get; set; } = "";          // extracted text; pages marked as "[page N]"
    public string UploadedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Section
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public string ConfigKey { get; set; } = "";   // section type (SectionConfig.Key); "custom" may occur several times
    public string Number { get; set; } = "";
    public int Order { get; set; }
    public string Title { get; set; } = "";       // the client-facing title of this part of the proposal
    /// <summary>Part of this proposal's outline. Excluded sections keep their work but are not drafted or exported.</summary>
    public bool Included { get; set; } = true;
    /// <summary>What the bid manager / outline agent wants in this part (scope, length, format, focus).</summary>
    public string? Instructions { get; set; }
    public string Origin { get; set; } = SectionOrigin.Default;
    /// <summary>The RFP point this part answers, e.g. "Anlage I, workshop agenda item 4" or "9. Submission instructions".</summary>
    public string? RfpRef { get; set; }
    /// <summary>Why the outline contains this part (shown in the outline step).</summary>
    public string? OutlineReason { get; set; }
    /// <summary>Checklist items this client explicitly asks for, on top of the type's checklist (keys rfp-N / user-N).</summary>
    public List<ChecklistItem> ExtraChecklist { get; set; } = [];
    /// <summary>document | slides — how this part is delivered (see <see cref="Data.OutputForm"/>).</summary>
    public string OutputForm { get; set; } = Data.OutputForm.Document;
    /// <summary>Length budget from the RFP / bid manager: max pages (document) or the time slot in minutes (slides).</summary>
    public int? BudgetPages { get; set; }
    public int? BudgetMinutes { get; set; }
    public string FillMode { get; set; } = Data.FillMode.Generated;
    public int? OwnerExpertId { get; set; }
    public string? OwnerReason { get; set; }
    public List<int> BackupExpertIds { get; set; } = [];
    public string Status { get; set; } = SectionStatus.Pending;
    public int ReadinessPct { get; set; }           // computed by Readiness.Compute, never by the model
    public List<SectionItem> Items { get; set; } = [];
    public string Content { get; set; } = "";       // current draft, markdown
    public List<SectionQuestion> Questions { get; set; } = [];
    public int Version { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // What the agent is doing with this section right now, shown live in the UI.
    public string AgentState { get; set; } = AgentStates.Idle;   // idle | queued | working
    public string? AgentNote { get; set; }                       // e.g. "Reviewing 2 answers from Ondřej Král"
    public DateTime? AgentUpdatedAt { get; set; }
}

public static class AgentStates
{
    public const string Idle = "idle";
    public const string Queued = "queued";   // waiting a few seconds for more answers
    public const string Working = "working";
}

/// <summary>Agent's verdict on an expert answer (SectionQuestion.AgentVerdict).</summary>
public static class AnswerVerdict
{
    public const string Pending = "pending";           // answered, waiting for the agent
    public const string Used = "used";                 // worked into a proposed change (see PatchId)
    public const string Insufficient = "insufficient"; // not enough; a follow-up question was asked
    public const string Conflict = "conflict";         // contradicts a source or another answer; follow-up asked
}

public class SectionItem
{
    public string Key { get; set; } = "";
    public string Text { get; set; } = "";
    public int Weight { get; set; } = 1;
    public string State { get; set; } = ItemState.Missing;
    public string? Note { get; set; }               // what was found / what is missing
    public List<SourceRef> Sources { get; set; } = [];
}

public class SourceRef
{
    public string Kind { get; set; } = "";          // rfp | kb_document | kb_project | material | expert
    public string Ref { get; set; } = "";           // e.g. "rfp.pdf p.14", "kb_document:7", "expert:3"
    public string? Quote { get; set; }              // literal excerpt for rfp/material sources
}

public class SectionQuestion
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Text { get; set; } = "";
    public string? ItemKey { get; set; }
    public int? AssigneeExpertId { get; set; }      // routed by the playbook (contributor for this item, else section owner)
    public string? AssigneeReason { get; set; }
    public string Status { get; set; } = "open";    // open | answered
    public string? Answer { get; set; }
    public string? AnsweredBy { get; set; }
    public DateTime? AnsweredAt { get; set; }
    public string? AgentVerdict { get; set; }       // null while open; then AnswerVerdict.*
    public string? AgentNote { get; set; }          // one sentence for the user: what the agent did with the answer and why
    public int? PatchId { get; set; }               // proposed change that uses this answer
    public string? FollowUpOf { get; set; }         // id of the question this one follows up
    // Closed form (W3): how the expert answers. Old rows read as text / 0 points (JSON column, defaults apply).
    public string Kind { get; set; } = QuestionKind.Text;   // text | confirm | choice | number | upload
    public List<string> Options { get; set; } = [];         // choice: 2-5 options
    public string? Suggestion { get; set; }                 // AI's proposed answer (confirm / choice / number)
    public SourceRef? SuggestionSource { get; set; }        // where a suggestion with a figure comes from
    public string? Unit { get; set; }                       // number: "%", "EUR / month", "MD"
    public int Points { get; set; }                         // impact on the section (engine-computed), top 3 shown first
}

public static class QuestionKind
{
    public const string Text = "text";
    public const string Confirm = "confirm";
    public const string Choice = "choice";
    public const string Number = "number";
    public const string Upload = "upload";
    public static readonly string[] All = [Text, Confirm, Choice, Number, Upload];
}

public class SectionPatch
{
    public int Id { get; set; }
    public int SectionId { get; set; }
    public int BaseVersion { get; set; }
    public string Summary { get; set; } = "";
    public string? NewContent { get; set; }         // full new markdown, or null if only items change
    public List<ItemUpdate> ItemUpdates { get; set; } = [];
    public string Status { get; set; } = "proposed"; // proposed | accepted | rejected | superseded
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string Origin { get; set; } = "assistant";  // assistant (chat) | answers (agent reviewed expert answers)
    public List<string> QuestionIds { get; set; } = []; // answers this change is based on
}

public class ItemUpdate
{
    public string Key { get; set; } = "";
    public string State { get; set; } = "";
    public string? Note { get; set; }
    public string? Reason { get; set; }             // why the agent proposes this change (shown to the user)
    public List<SourceRef> Sources { get; set; } = [];
}

public class ChatMessage
{
    public int Id { get; set; }
    public int SectionId { get; set; }
    public string Role { get; set; } = "user";      // user | assistant
    public string Author { get; set; } = "";
    public string Content { get; set; } = "";
    public int? PatchId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class TaskItem
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public int SectionId { get; set; }
    public int ExpertId { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Status { get; set; } = "open";    // open | done
    public DateOnly? DueDate { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Live trace of what the agents and the engine did; the web app polls it.</summary>
public class AgentEvent
{
    public long Id { get; set; }
    public int ProjectId { get; set; }
    public int? SectionId { get; set; }
    public string Kind { get; set; } = "info";      // info | tool | result | error
    public string Message { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// ---------- Section workspace (F1, W2): the expert's review, see .appdoc/workspace/README.md ----------

public static class ReviewVerdict
{
    public const string Approve = "approve";
    public const string Return = "return";
}

/// <summary>The expert's review of a section: scores per evaluation criterion and the final verdict. One per section.</summary>
public class SectionReview
{
    public int Id { get; set; }
    public int SectionId { get; set; }
    public string Author { get; set; } = "";        // who changed it last
    public List<CriterionScore> Scores { get; set; } = [];
    public string? Verdict { get; set; }            // null | approve | return
    public string? Comment { get; set; }
    /// <summary>Keys of the blocking gates that failed when the expert approved anyway (override with a comment).</summary>
    public List<string> OverriddenGates { get; set; } = [];
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class CriterionScore
{
    public string CriterionId { get; set; } = "";   // "C1".. (evaluation criteria of the RFP brief, as the outline maps them)
    public int Score { get; set; }                  // 1-5
    public string? Comment { get; set; }
}

// ---------- Section history (workspace W1, see .appdoc/workspace/README.md) ----------

public static class ActorKind
{
    public const string Ai = "ai";
    public const string Person = "person";
}

public static class RevisionOrigin
{
    public const string Draft = "draft";         // analysis / re-draft by the drafter
    public const string Answers = "answers";     // accepted patch from the answer reviewer
    public const string Assistant = "assistant"; // accepted patch from the section chat
    public const string Manual = "manual";       // edited by a person
    public const string Improve = "improve";     // judge / improve round (later)
    public const string System = "system";       // backfill or a change made outside the history
}

/// <summary>One state of <see cref="Section.Content"/>: written on every content change / version bump (SectionHistory.Record).</summary>
public class SectionRevision
{
    public int Id { get; set; }
    public int SectionId { get; set; }
    public int Version { get; set; }
    public string Content { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string ActorKind { get; set; } = Data.ActorKind.Ai;   // ai | person
    public string Actor { get; set; } = "AI";                   // "AI" or the person's name
    public string Origin { get; set; } = RevisionOrigin.System; // RevisionOrigin.*
    public string? Reason { get; set; }                         // one line: why
    public int? PatchId { get; set; }
    public List<string> QuestionIds { get; set; } = [];
}

/// <summary>Last time a person (persona name, no accounts) opened a section workspace.</summary>
public class SectionVisit
{
    public int Id { get; set; }
    public int SectionId { get; set; }
    public string Viewer { get; set; } = "";
    public DateTime LastSeenAt { get; set; } = DateTime.UtcNow;
}
