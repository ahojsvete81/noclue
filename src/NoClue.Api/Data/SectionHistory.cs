using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;

namespace NoClue.Api.Data;

// View shapes of GET /sections/{id}/changes (contract: .appdoc/workspace/README.md, W1).
public sealed record ActorSummary(int Changes, List<string> Summary);
public sealed record ChangeEvent(DateTime At, string ActorKind, string Actor, string Kind, string What, string? Why, int? RevisionId);
public sealed record ParagraphChange(int Index, string? Heading, string Kind, string? Before, string? After, string ActorKind, string Actor, string? Why, int RevisionId);
public sealed record ParagraphAttribution(int Index, string? Heading, string ActorKind, string Actor, DateTime At, string? Why, int RevisionId);
public sealed record ScorePoint(DateTime At, double Score);
public sealed record ChangesView(DateTime? Since, DateTime Until, ActorSummary Ai, ActorSummary People, List<ChangeEvent> Timeline,
    List<ParagraphChange> Paragraphs, List<ParagraphAttribution> Current, List<ScorePoint> ScoreTrend);

/// <summary>
/// Section history (workspace W1): every change of <see cref="Section.Content"/> / <see cref="Section.Version"/> writes a
/// <see cref="SectionRevision"/> through <see cref="Record"/>; <see cref="BuildChangesAsync"/> turns revisions, answers,
/// patch decisions and check events into "what changed since my last visit".
/// </summary>
public static partial class SectionHistory
{
    public const string AiActor = "AI";
    public const string BackfillReason = "before history was recorded";

    /// <summary>
    /// Adds a revision of the section's current content and version (saved with the caller's next SaveChanges).
    /// Call it right after changing <c>Content</c> / bumping <c>Version</c>.
    /// </summary>
    public static SectionRevision Record(NoClueDb db, Section section, string actorKind, string actor, string origin, string? reason,
        int? patchId = null, IEnumerable<string>? questionIds = null)
    {
        var r = new SectionRevision
        {
            SectionId = section.Id, Version = section.Version, Content = section.Content ?? "", CreatedAt = DateTime.UtcNow,
            ActorKind = actorKind == ActorKind.Person ? ActorKind.Person : ActorKind.Ai,
            Actor = string.IsNullOrWhiteSpace(actor) ? (actorKind == ActorKind.Person ? "Someone" : AiActor) : actor.Trim(),
            Origin = origin, Reason = OneLine(reason), PatchId = patchId, QuestionIds = questionIds?.ToList() ?? [],
        };
        db.SectionRevisions.Add(r);
        return r;
    }

    /// <summary>Revision of an accepted patch: the AI is the author; the reason names the patch and whose answers / chat it came from.</summary>
    public static async Task<SectionRevision> RecordPatchAsync(NoClueDb db, Section section, SectionPatch patch)
    {
        string? from = null;
        string origin;
        if (patch.Origin == "answers")
        {
            origin = RevisionOrigin.Answers;
            var names = section.Questions.Where(q => patch.QuestionIds.Contains(q.Id) && !string.IsNullOrWhiteSpace(q.AnsweredBy))
                .Select(q => q.AnsweredBy!.Trim()).ToList();
            var distinct = names.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            from = distinct.Count switch
            {
                0 => null,
                1 when names.Count == 1 => $"from {First(distinct[0])}'s answer",
                1 => $"from {First(distinct[0])}'s {names.Count} answers",
                _ => $"from {string.Join(", ", distinct.SkipLast(1).Select(First))} and {First(distinct[^1])}'s answers",
            };
        }
        else if (patch.Origin == PatchOrigin.Improve)
        {
            origin = RevisionOrigin.Improve;
            var asker = await db.SectionImproveRounds.AsNoTracking().Where(r => r.PatchId == patch.Id).Select(r => r.Author).FirstOrDefaultAsync();
            from = string.IsNullOrWhiteSpace(asker) ? "Improve with AI" : $"Improve with AI asked by {First(asker)}";
        }
        else
        {
            origin = RevisionOrigin.Assistant;
            var asker = await db.ChatMessages.AsNoTracking()
                .Where(m => m.SectionId == section.Id && m.Role == "user" && m.CreatedAt <= patch.CreatedAt)
                .OrderByDescending(m => m.Id).Select(m => m.Author).FirstOrDefaultAsync();
            from = string.IsNullOrWhiteSpace(asker) ? "from the assistant chat" : $"asked by {First(asker)} in chat";
        }
        var summary = string.IsNullOrWhiteSpace(patch.Summary) ? $"change #{patch.Id}" : Trim(OneLine(patch.Summary)!, 140);
        return Record(db, section, ActorKind.Ai, AiActor, origin, from is null ? summary : $"{summary} · {from}", patch.Id, patch.QuestionIds);
    }

    /// <summary>Sections that have content but no revision get one synthetic revision (startup).</summary>
    public static Task BackfillAsync(NoClueDb db) => db.Database.ExecuteSqlRawAsync("""
        INSERT INTO dbo.SectionRevisions (SectionId, Version, Content, CreatedAt, ActorKind, Actor, Origin, Reason, PatchId, QuestionIds)
        SELECT s.Id, s.Version, s.Content, s.UpdatedAt, N'ai', N'AI', N'system', N'before history was recorded', NULL, N'[]'
        FROM dbo.Sections s
        WHERE LEN(s.Content) > 0 AND NOT EXISTS (SELECT 1 FROM dbo.SectionRevisions r WHERE r.SectionId = s.Id);
        """);

    /// <summary>
    /// On access: a section with content but no revision gets the backfill revision; content changed by a code path that
    /// did not record a revision gets a system revision, so the history always ends at the current content.
    /// </summary>
    public static async Task EnsureCurrentAsync(NoClueDb db, Section section)
    {
        var last = await db.SectionRevisions.AsNoTracking().Where(r => r.SectionId == section.Id)
            .OrderByDescending(r => r.Id).FirstOrDefaultAsync();
        if (last is null && section.Content.Length == 0) return;
        if (last is not null && last.Content == section.Content) return;
        var r = Record(db, section, ActorKind.Ai, AiActor, RevisionOrigin.System, last is null ? BackfillReason : "changed outside the history");
        if (last is null) r.CreatedAt = section.UpdatedAt;
        await db.SaveChangesAsync();
    }

    // ---------- visits ----------

    /// <summary>Records now as the viewer's last visit; returns the previous one (null on the first visit).</summary>
    public static async Task<DateTime?> VisitAsync(NoClueDb db, int sectionId, string viewer)
    {
        viewer = viewer.Trim();
        var v = await db.SectionVisits.FirstOrDefaultAsync(x => x.SectionId == sectionId && x.Viewer == viewer);
        DateTime? previous = v?.LastSeenAt;
        if (v is null) db.SectionVisits.Add(v = new SectionVisit { SectionId = sectionId, Viewer = viewer });
        v.LastSeenAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return previous;
    }

    public static async Task<DateTime?> LastVisitAsync(NoClueDb db, int sectionId, string viewer)
    {
        viewer = viewer.Trim();
        return await db.SectionVisits.AsNoTracking().Where(x => x.SectionId == sectionId && x.Viewer == viewer)
            .Select(x => (DateTime?)x.LastSeenAt).FirstOrDefaultAsync();
    }

    // ---------- changes ----------

    [GeneratedRegex(@"^(?<who>.+?) approved section '")] private static partial Regex SectionApprovedRx();
    [GeneratedRegex(@"^(?<who>.+?) approved item '(?<item>.*)'$")] private static partial Regex ItemApprovedRx();

    private static bool IsCheck(string m) =>
        m.Contains(" · figure check:", StringComparison.Ordinal) || m.Contains("requirement coverage", StringComparison.Ordinal)
        || m.Contains(" · grounding audit:", StringComparison.Ordinal);

    public static async Task<ChangesView> BuildChangesAsync(NoClueDb db, Section section, DateTime? since, string? viewer)
    {
        await EnsureCurrentAsync(db, section);
        var until = DateTime.UtcNow;
        var revs = await db.SectionRevisions.AsNoTracking().Where(r => r.SectionId == section.Id).OrderBy(r => r.Id).ToListAsync();
        bool InWindow(DateTime at) => (since is null || at > since) && at <= until;

        // ---- paragraph lineage over all revisions ----
        var lineage = new List<int[]>();
        var paras = new List<List<ContentParagraph>>();
        var lastChanged = new Dictionary<int, SectionRevision>();
        var removedBy = new Dictionary<int, SectionRevision>();
        List<ContentParagraph> prevP = [];
        int[] prevL = [];
        var next = 0;
        for (var i = 0; i < revs.Count; i++)
        {
            var rev = revs[i];
            var p = Paragraphs.Split(rev.Content);
            // An empty revision in the middle (reset before a new analysis) is transient: the next draft is compared
            // with the content before it, so paragraphs that survive a re-draft keep their identity.
            if (p.Count == 0 && i < revs.Count - 1 && prevP.Count > 0)
            {
                lineage.Add([]);
                paras.Add(p);
                continue;
            }
            var map = Paragraphs.Match(prevP, p);
            var l = new int[p.Count];
            for (var n = 0; n < p.Count; n++)
            {
                if (map[n] >= 0)
                {
                    l[n] = prevL[map[n]];
                    if (Paragraphs.Normalize(p[n].Text) != Paragraphs.Normalize(prevP[map[n]].Text)) lastChanged[l[n]] = rev;
                }
                else
                {
                    l[n] = next++;
                    lastChanged[l[n]] = rev;
                }
            }
            var kept = map.Where(m => m >= 0).ToHashSet();
            for (var o = 0; o < prevP.Count; o++)
                if (!kept.Contains(o)) removedBy[prevL[o]] = rev;
            lineage.Add(l);
            paras.Add(p);
            prevP = p;
            prevL = l;
        }

        var current = new List<ParagraphAttribution>();
        var changes = new List<ParagraphChange>();
        if (revs.Count > 0)
        {
            var nowI = revs.Count - 1;
            var nowP = paras[nowI];
            var nowL = lineage[nowI];
            for (var n = 0; n < nowP.Count; n++)
            {
                var r = lastChanged[nowL[n]];
                current.Add(new ParagraphAttribution(n, nowP[n].Heading, r.ActorKind, r.Actor, Utc(r.CreatedAt), r.Reason, r.Id));
            }

            var baseI = since is null ? -1 : revs.FindLastIndex(r => r.CreatedAt <= since);
            var baseP = baseI < 0 ? [] : paras[baseI];
            var baseL = baseI < 0 ? [] : lineage[baseI];
            var baseAt = new Dictionary<int, int>();
            for (var o = 0; o < baseL.Length; o++) baseAt[baseL[o]] = o;
            var nowSet = nowL.ToHashSet();
            for (var n = 0; n < nowP.Count; n++)
            {
                var r = lastChanged[nowL[n]];
                if (!baseAt.TryGetValue(nowL[n], out var o))
                    changes.Add(new ParagraphChange(n, nowP[n].Heading, "added", null, nowP[n].Text, r.ActorKind, r.Actor, r.Reason, r.Id));
                else if (Paragraphs.Normalize(baseP[o].Text) != Paragraphs.Normalize(nowP[n].Text))
                    changes.Add(new ParagraphChange(n, nowP[n].Heading, "changed", baseP[o].Text, nowP[n].Text, r.ActorKind, r.Actor, r.Reason, r.Id));
            }
            for (var o = 0; o < baseP.Count; o++)
            {
                if (nowSet.Contains(baseL[o])) continue;
                var r = removedBy.GetValueOrDefault(baseL[o]) ?? revs[nowI];
                changes.Add(new ParagraphChange(o, baseP[o].Heading, "removed", baseP[o].Text, null, r.ActorKind, r.Actor, r.Reason, r.Id));
            }
            changes = changes.OrderBy(c => c.Index).ThenBy(c => c.Kind == "removed").ToList();
        }

        // ---- timeline ----
        var timeline = new List<ChangeEvent>();
        foreach (var r in revs.Where(r => InWindow(r.CreatedAt)))
            timeline.Add(new ChangeEvent(Utc(r.CreatedAt), r.ActorKind, r.Actor, "revision", RevisionWhat(r), r.Reason, r.Id));

        foreach (var q in section.Questions.Where(q => q.AnsweredAt is { } at && InWindow(at)))
            timeline.Add(new ChangeEvent(Utc(q.AnsweredAt!.Value), ActorKind.Person, q.AnsweredBy ?? "Someone", "answer",
                $"Answered \"{Trim(q.Text, 90)}\"", q.AgentNote is null ? null : Trim(OneLine(q.AgentNote)!, 160), null));

        var decided = await db.SectionPatches.AsNoTracking()
            .Where(p => p.SectionId == section.Id && (p.Status == "accepted" || p.Status == "rejected") && p.DecidedAt != null)
            .ToListAsync();
        foreach (var p in decided.Where(p => InWindow(p.DecidedAt!.Value)))
        {
            var accepted = p.Status == "accepted";
            timeline.Add(new ChangeEvent(Utc(p.DecidedAt!.Value), ActorKind.Person, p.DecidedBy ?? "Someone", accepted ? "approval" : "patch-rejected",
                $"{(accepted ? "Accepted" : "Rejected")} AI change #{p.Id} ({(p.Origin == "answers" ? "from answers" : p.Origin == PatchOrigin.Improve ? "from Improve with AI" : "from the assistant")})",
                string.IsNullOrWhiteSpace(p.Summary) ? null : Trim(OneLine(p.Summary)!, 160),
                accepted ? revs.LastOrDefault(r => r.PatchId == p.Id)?.Id : null));
        }

        var sinceEvent = since ?? DateTime.MinValue;
        var events = await db.AgentEvents.AsNoTracking()
            .Where(e => e.SectionId == section.Id && e.CreatedAt > sinceEvent)
            .OrderBy(e => e.Id).ToListAsync();
        var titlePrefix = section.Title + " · ";
        foreach (var e in events)
        {
            if (IsCheck(e.Message))
            {
                var what = e.Message.StartsWith(titlePrefix, StringComparison.Ordinal) ? e.Message[titlePrefix.Length..] : e.Message;
                timeline.Add(new ChangeEvent(Utc(e.CreatedAt), ActorKind.Ai, AiActor, "check", Trim(Capitalize(what), 200), null, null));
                continue;
            }
            if (SectionApprovedRx().Match(e.Message) is { Success: true } sa)
                timeline.Add(new ChangeEvent(Utc(e.CreatedAt), ActorKind.Person, sa.Groups["who"].Value, "approval", "Approved the section", null, null));
            else if (ItemApprovedRx().Match(e.Message) is { Success: true } ia)
                timeline.Add(new ChangeEvent(Utc(e.CreatedAt), ActorKind.Person, ia.Groups["who"].Value, "approval",
                    $"Approved item \"{Trim(ia.Groups["item"].Value, 90)}\"", null, null));
        }

        // AI scores (W5): one `score` event per stored score ("AI score 64 → 72"), the trend over all of them
        var scores = await db.SectionAiScores.AsNoTracking().Where(x => x.SectionId == section.Id).OrderBy(x => x.Id)
            .Select(x => new { x.CreatedAt, x.Overall, x.Version, x.Note }).ToListAsync();
        string? scoreLine = null;
        for (var i = 0; i < scores.Count; i++)
        {
            if (!InWindow(scores[i].CreatedAt)) continue;
            var before = i > 0 ? scores[i - 1].Overall : null;
            timeline.Add(new ChangeEvent(Utc(scores[i].CreatedAt), ActorKind.Ai, AiActor, "score",
                $"{(i > 0 ? $"AI score {Score(before)} → {Score(scores[i].Overall)}" : $"AI score {Score(scores[i].Overall)}")} (v{scores[i].Version})", scores[i].Note, null));
        }
        var inWindow = scores.Select((x, i) => (x, i)).Where(t => InWindow(t.x.CreatedAt)).ToList();
        if (inWindow.Count > 0)
        {
            var first = inWindow[0].i > 0 ? scores[inWindow[0].i - 1].Overall : inWindow[0].x.Overall;
            var last = inWindow[^1].x.Overall;
            scoreLine = inWindow[0].i > 0 || inWindow.Count > 1 ? $"AI score {Score(first)} → {Score(last)}" : $"AI score {Score(last)}";
        }
        var trend = scores.Where(x => x.Overall is not null).Select(x => new ScorePoint(Utc(x.CreatedAt), x.Overall!.Value)).ToList();

        timeline = timeline.OrderByDescending(t => t.At).ThenByDescending(t => t.RevisionId ?? 0).ToList();
        var ai = Summarize(timeline, changes, ActorKind.Ai, viewer);
        if (scoreLine is not null) ai.Summary.Add(scoreLine);

        return new ChangesView(since is null ? null : Utc(since.Value), Utc(until),
            ai, Summarize(timeline, changes, ActorKind.Person, viewer),
            timeline, changes, current, trend);
    }

    private static string Score(int? overall) => overall?.ToString() ?? "–";

    private static string RevisionWhat(SectionRevision r) => r.Origin switch
    {
        RevisionOrigin.Draft when r.Content.Length == 0 => $"Cleared for a new analysis (v{r.Version})",
        RevisionOrigin.Draft => $"Drafted the section (v{r.Version})",
        RevisionOrigin.Answers => $"Applied change #{r.PatchId} from answers (v{r.Version})",
        RevisionOrigin.Assistant => $"Applied change #{r.PatchId} from the assistant (v{r.Version})",
        RevisionOrigin.Manual => $"Edited the content (v{r.Version})",
        RevisionOrigin.Improve => $"Applied change #{r.PatchId} from Improve with AI (v{r.Version})",
        _ => $"Recorded the content (v{r.Version})",
    };

    private static ActorSummary Summarize(List<ChangeEvent> timeline, List<ParagraphChange> paragraphs, string kind, string? viewer)
    {
        var mine = timeline.Where(t => t.ActorKind == kind).ToList();
        var lines = new List<string>();
        if (kind == ActorKind.Ai)
        {
            var revs = mine.Where(t => t.Kind == "revision").ToList();
            var drafts = revs.Count(t => t.What.StartsWith("Drafted", StringComparison.Ordinal));
            if (drafts > 0) lines.Add(drafts == 1 ? Capitalize(revs.First(t => t.What.StartsWith("Drafted", StringComparison.Ordinal)).Why ?? "drafted") : $"{drafts} drafts");
            var fromAnswers = revs.Count(t => t.What.Contains("from answers", StringComparison.Ordinal));
            if (fromAnswers > 0) lines.Add(Plural(fromAnswers, "change") + " from answers");
            var fromChat = revs.Count(t => t.What.Contains("from the assistant", StringComparison.Ordinal));
            if (fromChat > 0) lines.Add(Plural(fromChat, "change") + " from the assistant");
            var fromImprove = revs.Count(t => t.What.Contains("from Improve with AI", StringComparison.Ordinal));
            if (fromImprove > 0) lines.Add(Plural(fromImprove, "change") + " from Improve with AI");
            AddParagraphLines(lines, paragraphs.Where(p => p.ActorKind == kind).ToList());
            var checks = mine.Count(t => t.Kind == "check");
            if (checks > 0) lines.Add(Plural(checks, "check"));
        }
        else
        {
            foreach (var who in mine.GroupBy(t => t.Actor, StringComparer.OrdinalIgnoreCase))
            {
                var name = viewer is not null && who.Key.Equals(viewer.Trim(), StringComparison.OrdinalIgnoreCase) ? "You" : First(who.Key);
                var answered = who.Count(t => t.Kind == "answer");
                if (answered > 0) lines.Add($"{name} answered {Plural(answered, "question")}");
                var accepted = who.Count(t => t.Kind == "approval" && t.What.StartsWith("Accepted", StringComparison.Ordinal));
                if (accepted > 0) lines.Add($"{name} accepted {Plural(accepted, "AI change")}");
                var rejected = who.Count(t => t.Kind == "patch-rejected");
                if (rejected > 0) lines.Add($"{name} rejected {Plural(rejected, "AI change")}");
                var edits = who.Count(t => t.Kind == "revision");
                if (edits > 0) lines.Add(edits == 1 ? $"{name} edited the content" : $"{name} edited the content {edits}×");
                if (who.Any(t => t.Kind == "approval" && t.What == "Approved the section")) lines.Add($"{name} approved the section");
                var items = who.Count(t => t.Kind == "approval" && t.What.StartsWith("Approved item", StringComparison.Ordinal));
                if (items > 0) lines.Add($"{name} approved {Plural(items, "item")}");
                var reviews = who.Count(t => t.Kind == "review");
                if (reviews > 0) lines.Add($"{name} reviewed the section");
            }
            AddParagraphLines(lines, paragraphs.Where(p => p.ActorKind == kind).ToList());
        }
        return new ActorSummary(mine.Count, lines);
    }

    private static void AddParagraphLines(List<string> lines, List<ParagraphChange> p)
    {
        var added = p.Count(x => x.Kind == "added");
        var changed = p.Count(x => x.Kind == "changed");
        var removed = p.Count(x => x.Kind == "removed");
        if (added > 0) lines.Add($"{added} new paragraph{(added == 1 ? "" : "s")}");
        if (changed > 0) lines.Add($"{changed} changed paragraph{(changed == 1 ? "" : "s")}");
        if (removed > 0) lines.Add($"{removed} removed paragraph{(removed == 1 ? "" : "s")}");
    }

    // ---------- helpers ----------

    private static DateTime Utc(DateTime d) => d.Kind == DateTimeKind.Utc ? d : DateTime.SpecifyKind(d, DateTimeKind.Utc);
    private static string Plural(int n, string word) => $"{n} {word}{(n == 1 ? "" : "s")}";
    private static string First(string name) => name.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? name;
    private static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
    private static string Trim(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";

    private static string? OneLine(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var line = Regex.Replace(s, @"\s+", " ").Trim();
        return Trim(line, 220);
    }
}
