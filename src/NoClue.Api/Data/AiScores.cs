using NoClue.Api.Agents;

namespace NoClue.Api.Data;

// Section workspace F1, stream W5: the stored AI score of a section (SectionJudge) and the "Improve with AI" rounds.
// Contract and rules: .appdoc/workspace/README.md ("W5 as built").

/// <summary>One run of <see cref="SectionJudge"/> on one version of a section (table SectionAiScores).</summary>
public class SectionAiScore
{
    public int Id { get; set; }
    public int SectionId { get; set; }
    /// <summary>The section version that was scored; the score is stale once the section has a newer version.</summary>
    public int Version { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    /// <summary>0-100 (weighted applicable criteria); null when no criterion applies to this part.</summary>
    public int? Overall { get; set; }
    public List<CriterionVerdict> PerCriterion { get; set; } = [];
    public List<JudgeFinding> Findings { get; set; } = [];
    /// <summary><see cref="ScoreTrigger"/>.*</summary>
    public string Trigger { get; set; } = ScoreTrigger.Manual;
    /// <summary>One line: why it was scored ("after the analysis", "after accepting change #12", "requested by Jiří").</summary>
    public string? Note { get; set; }
}

/// <summary>SectionPatch.Origin values besides "assistant" and "answers".</summary>
public static class PatchOrigin
{
    public const string Improve = "improve";     // Improve with AI (W5)
}

public static class ScoreTrigger
{
    public const string Analysis = "analysis";   // automatically, once per section at the end of an analysis
    public const string Manual = "manual";       // POST /sections/{id}/score
    public const string Improve = "improve";     // start of an improve round (no fresh score)
    public const string Accept = "accept";       // an improve patch was accepted
}

/// <summary>One "Improve with AI" round of a section (table SectionImproveRounds).</summary>
public class SectionImproveRound
{
    public int Id { get; set; }
    public int SectionId { get; set; }
    public string Author { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? FinishedAt { get; set; }
    /// <summary><see cref="ImproveStatus"/>.*</summary>
    public string Status { get; set; } = ImproveStatus.Running;
    /// <summary>The score the round worked from (fresh or reused) and its overall.</summary>
    public int? ScoreId { get; set; }
    public int? ScoreBefore { get; set; }
    /// <summary>Overall of the score taken after the round's patch was accepted (null until then).</summary>
    public int? ScoreAfter { get; set; }
    public int? PatchId { get; set; }
    /// <summary>What the round did with each finding of the score.</summary>
    public List<ImproveOutcome> Outcomes { get; set; } = [];
    public List<string> QuestionIds { get; set; } = [];
    /// <summary>Positions only the bid manager can take (shown as expectations of state decision).</summary>
    public List<string> Decisions { get; set; } = [];
    /// <summary>One line for the user (the summary, the stop message or the error).</summary>
    public string? Message { get; set; }
    public List<string> OpenPoints { get; set; } = [];
    public int LlmCalls { get; set; }
    public long TokensIn { get; set; }
    public long TokensOut { get; set; }
}

/// <param name="Outcome">fixed | question | decision | skipped</param>
public sealed record ImproveOutcome(int Finding, string Kind, string Text, string Outcome, string What);

public static class ImproveStatus
{
    public const string Running = "running";
    public const string Done = "done";
    public const string Stopped = "stopped";   // the stop rule: the AI cannot improve this much further
    public const string Failed = "failed";
}

// ---------- views ----------

public sealed record SectionScoreView(int Id, int SectionId, int Version, DateTime CreatedAt, int? Overall, string Trigger, string? Note,
    List<CriterionVerdict> PerCriterion, List<JudgeFinding> Findings)
{
    public static SectionScoreView From(SectionAiScore s) => new(s.Id, s.SectionId, s.Version, DateTime.SpecifyKind(s.CreatedAt, DateTimeKind.Utc),
        s.Overall, s.Trigger, s.Note, s.PerCriterion, s.Findings);
}

public sealed record ScoreHistoryPoint(int Id, int Version, DateTime At, int? Overall, string Trigger, string? Note);

/// <param name="Stale">true when the section has a newer version than the latest score</param>
/// <param name="Running">a score or an improve round is running on the section</param>
public sealed record ScoreStatusView(int SectionId, int SectionVersion, bool Running, bool Stale, SectionScoreView? Latest, List<ScoreHistoryPoint> History);
