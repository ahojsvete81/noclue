using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NoClue.Api.Data;

namespace NoClue.Api.Agents;

/// <summary>
/// What counts as a source for figures (numbers, dates, requirement IDs) in a section's text, shared by the drafter,
/// the answer reviewer and the assistant. Winning-section examples are never part of it.
/// </summary>
public static class FigureSources
{
    /// <summary>RFP, materials, knowledge-base documents and projects, experts.</summary>
    public static List<string> Base(KnowledgeContext ctx)
    {
        var texts = new List<string>();
        texts.AddRange(ctx.RfpFiles.Select(f => f.Text));
        texts.AddRange(ctx.Materials.Select(f => f.Text));
        texts.AddRange(ctx.Documents.Select(d => d.Title + "\n" + d.Content));
        texts.AddRange(ctx.KbProjects.Select(p => $"{p.Name} {p.Customer} {p.Year}\n{p.Summary}\n{p.Outcome}"));
        texts.AddRange(ctx.Experts.Select(e => $"{e.Name} {e.AllocationPct} % {100 - e.AllocationPct} %\n{e.Bio}"));
        if (RfpBrief.FromJson(ctx.Project.RfpBrief) is { Requirements.Count: > 0 } brief)
            texts.Add(string.Join(" ", brief.Requirements.Select(r => r.Id)));
        return texts;
    }

    public static List<DateOnly> KnownDates(KnowledgeContext ctx)
    {
        var d = new List<DateOnly> { DateOnly.FromDateTime(DateTime.UtcNow) };
        if (ctx.Project.Deadline is { } dl) d.Add(dl);
        d.AddRange(ctx.Experts.Select(e => e.AvailableFrom).OfType<DateOnly>());
        d.AddRange(ctx.Documents.Select(x => x.ValidUntil).OfType<DateOnly>());
        return d;
    }

    /// <summary>Section keys this section builds on: config dependsOn plus the playbook's inputs.sections.</summary>
    public static List<string> ReadsFrom(SectionConfig? c, Playbook? pb)
        => (c?.DependsOn ?? []).Concat(pb?.Inputs.Sections ?? []).Where(k => k != c?.Key).Distinct().ToList();

    /// <summary>Current content of the included sections this one builds on.</summary>
    public static async Task<List<string>> DependencyContentsAsync(NoClueDb db, Section s, SectionConfig? cfg, Playbook? pb, CancellationToken ct)
    {
        var keys = ReadsFrom(cfg, pb);
        if (keys.Count == 0) return [];
        return await db.Sections.AsNoTracking()
            .Where(x => x.ProjectId == s.ProjectId && x.Id != s.Id && x.Included && keys.Contains(x.ConfigKey))
            .Select(x => x.Content).ToListAsync(ct);
    }

    /// <summary>The RFP brief block for prompts, or null.</summary>
    public static string? BriefBlock(Project p)
        => RfpBrief.FromJson(p.RfpBrief) is { } brief
            ? "RFP brief (structured reading of the whole RFP; use its requirement IDs exactly, quote the RFP itself, not the brief):\n" + brief.Format()
            : null;
}

/// <summary>Outcome of the figure check of a proposed change.</summary>
public sealed record PatchFigureResult(string? Content, List<string> Errors, List<FactCheck.Finding> Unsourced, List<FactCheck.Finding> ChatOnly)
{
    /// <summary>One line for the patch summary / the trace, or null when every figure has a document source.</summary>
    public string? Note(string? chatAuthor = null)
    {
        var parts = new List<string>();
        if (ChatOnly.Count > 0)
            parts.Add($"figures only from the chat{(chatAuthor is null ? "" : $" ({chatAuthor})")}, no document backs them: {FactCheck.Describe(ChatOnly)}");
        if (Unsourced.Count > 0) parts.Add($"unverified figures marked [TBD]: {FactCheck.Describe(Unsourced)}");
        return parts.Count == 0 ? null : string.Join("; ", parts);
    }
}

/// <summary>
/// DR-08: the drafter's figure check applied to the proposed changes of the answer reviewer and the assistant.
/// Figures need a source in <c>sources</c> or a declared calculation (derivedFigures). Figures found only in
/// <c>chat</c> (what the expert typed in the workspace chat) are accepted but reported, so the patch carries the flag.
/// On the final attempt unsourced figures are marked **[TBD: verify source]** in the content.
/// </summary>
public static class PatchFigures
{
    public static PatchFigureResult Check(string? content, JsonElement args, IReadOnlyCollection<string> sources, IReadOnlyCollection<string> chat,
        List<DateOnly> dates, string language, bool final)
    {
        if (string.IsNullOrWhiteSpace(content)) return new PatchFigureResult(content, [], [], []);
        var facts = new FactCheck(sources, dates);
        facts.AddDerived(args);
        var unsourced = facts.Check(content);
        var errors = new List<string>(facts.Errors);
        var chatOnly = new List<FactCheck.Finding>();
        if (unsourced.Count > 0 && chat.Count > 0)
        {
            var withChat = new FactCheck(sources.Concat(chat), dates);
            withChat.AddDerived(args);
            var still = withChat.Check(content).Select(f => f.Index).ToHashSet();
            chatOnly = unsourced.Where(f => !still.Contains(f.Index)).ToList();
            unsourced = unsourced.Where(f => still.Contains(f.Index)).ToList();
        }
        if (unsourced.Count > 0)
            errors.Add($"figures in newContent without a source: {FactCheck.Describe(unsourced)}. Take figures only from the RFP, the knowledge base, " +
                       "materials, the expert's answers or statements, the sections this one builds on or the current content; declare calculations " +
                       "in derivedFigures; otherwise write **[TBD: ...]** instead of the figure");
        if (final && unsourced.Count > 0) content = FactCheck.Flag(content, unsourced, language);
        return new PatchFigureResult(content, errors, unsourced, chatOnly);
    }
}
