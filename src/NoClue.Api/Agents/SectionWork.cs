using Microsoft.EntityFrameworkCore;
using NoClue.Api.Data;

namespace NoClue.Api.Agents;

/// <summary>Live "what is the agent doing" state of a section. Updates only these columns, so it never races with Questions/Items.</summary>
public static class AgentStatus
{
    public static async Task SetAsync(IServiceScopeFactory scopes, int sectionId, string state, string? note)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NoClueDb>();
        var now = DateTime.UtcNow;
        note = note is null ? null : EventWriter.Trim(note, 300);
        await db.Sections.Where(s => s.Id == sectionId).ExecuteUpdateAsync(u => u
            .SetProperty(s => s.AgentState, state)
            .SetProperty(s => s.AgentNote, note)
            .SetProperty(s => s.AgentUpdatedAt, now));
    }
}

/// <summary>Keeps question tasks in step with the open questions of a section.</summary>
public static class QuestionTasks
{
    public const string AnswerPrefix = "Answer ";

    public static string AnswerTitle(int n, string sectionTitle) => $"Answer {n} question{(n == 1 ? "" : "s")} in {sectionTitle}";

    /// <summary>
    /// For a contributor: open / update / close their "Answer N questions in &lt;section&gt;" task.
    /// For the section owner: questions live in "Complete &lt;section&gt;"; it is (re)opened while they have open questions.
    /// Does not save; the caller saves. Returns a short description of what changed, or null.
    /// </summary>
    public static async Task<string?> SyncAsync(NoClueDb db, Section s, int expertId)
    {
        var mine = s.Questions.Where(q => q.Status == "open" && q.AssigneeExpertId == expertId).ToList();
        var tasks = await db.Tasks.Where(t => t.SectionId == s.Id && t.ExpertId == expertId).OrderByDescending(t => t.Id).ToListAsync();
        var project = await db.Projects.AsNoTracking().FirstAsync(p => p.Id == s.ProjectId);
        var due = RoutingContext.DueDateFor(project);
        var desc = string.Join("\n", mine.Select(q => $"- {q.Text}" + (q.FollowUpOf is null ? "" : " (follow-up to your answer)")));

        if (expertId == s.OwnerExpertId)
        {
            var complete = tasks.FirstOrDefault(t => t.Title.StartsWith("Complete ", StringComparison.Ordinal));
            if (mine.Count == 0) return null;
            if (complete is null)
            {
                db.Tasks.Add(new TaskItem { ProjectId = s.ProjectId, SectionId = s.Id, ExpertId = expertId, Title = $"Complete {s.Title}", Description = "Questions:\n" + desc, DueDate = due });
                return "task opened";
            }
            complete.Description = "Questions:\n" + desc;
            if (complete.Status == "done") { complete.Status = "open"; return "task reopened"; }
            return null;
        }

        var answer = tasks.FirstOrDefault(t => t.Title.StartsWith(AnswerPrefix, StringComparison.Ordinal) && t.Status == "open")
                     ?? tasks.FirstOrDefault(t => t.Title.StartsWith(AnswerPrefix, StringComparison.Ordinal));
        if (mine.Count == 0)
        {
            if (answer is { Status: "open" }) { answer.Status = "done"; return "task closed"; }
            return null;
        }
        if (answer is null)
        {
            db.Tasks.Add(new TaskItem { ProjectId = s.ProjectId, SectionId = s.Id, ExpertId = expertId, Title = AnswerTitle(mine.Count, s.Title), Description = desc, DueDate = due });
            return "task opened";
        }
        var reopened = answer.Status == "done";
        answer.Status = "open";
        answer.Title = AnswerTitle(mine.Count, s.Title);
        answer.Description = desc;
        return reopened ? "task reopened" : null;
    }
}
