using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NoClue.Api.Agents;
using NoClue.Api.Data;
using NoClue.Api.Documents;

namespace NoClue.Api.Endpoints;

// Knowledge-base intake: upload a company document, the reader agent proposes entries, a person approves them.
// Entities: Data/KbIngest.cs. Reader: Agents/KbReader.cs. UI: web/src/simple/SimpleKnowledge*.tsx.

public record KbSourceView(int Id, string FileName, long SizeBytes, int PageCount, int TextLength, string UploadedBy, DateTime CreatedAt,
    string Status, string Summary, string? Error, int Proposed, int Known, int Approved, int Rejected);
public record KbSourceDetail(KbSourceView Source, string Text, List<KbSuggestion> Suggestions);
public record KbTextRequest(string? Title, string? Text, string? UploadedBy);
/// <summary>Approval, with the reviewer's corrections (null = keep what the reader proposed).</summary>
/// <param name="Area">Files a fact or text under another area of the checklist (the reader's choice can be wrong).</param>
/// <param name="Topic">Topic key of that area; empty for none.</param>
/// <param name="AsNew">Adds the entry next to the matched one instead of replacing it (the match was wrong, or both stay).</param>
public record KbApproveRequest(string? Author, string? Title = null, string? Content = null, string? Scope = null,
    DateOnly? AsOf = null, DateOnly? ValidUntil = null, bool ClearValidUntil = false, bool? ReferenceApproved = null,
    string? Area = null, string? Topic = null, bool AsNew = false, bool ClearAsOf = false);

public record KbTopicView(string Key, string Label, bool Covered);
public record KbEntryView(string Ref, string Kind, string Title, string Text, string? Scope, DateOnly? AsOf, DateOnly? ValidUntil, bool Expired, string? Source);
public record KbAreaView(string Key, string Title, string Hint, int Priority, int Count, int Target, List<KbTopicView> Topics, List<KbEntryView> Entries);
public record KbOverview(List<KbAreaView> Areas, int ToReview);

public static class KbIngestEndpoints
{
    private const int MaxPastedChars = 400_000;

    public static RouteGroupBuilder MapKbIngestEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/kb/sources", async (NoClueDb db, KbReader reader) => await ViewsAsync(db, reader, null));

        api.MapPost("/kb/sources", async (NoClueDb db, KbReader reader, IFormFile file, [FromForm] string? uploadedBy) =>
        {
            var (upload, error) = await ProjectEndpoints.ReadUploadAsync(file, uploadedBy);
            if (upload is null) return Results.BadRequest(new { message = error });
            if (string.IsNullOrWhiteSpace(upload.Text))
                return Results.BadRequest(new { message = $"No text could be read from '{upload.FileName}'. A scanned PDF needs text recognition (OCR) first." });
            var src = new KbSource
            {
                FileName = upload.FileName, ContentType = upload.ContentType, SizeBytes = upload.SizeBytes,
                PageCount = upload.PageCount, Text = upload.Text, UploadedBy = upload.UploadedBy,
            };
            db.KbSources.Add(src);
            await db.SaveChangesAsync();
            reader.Start(src.Id);
            return Results.Ok((await ViewsAsync(db, reader, src.Id)).Single());
        }).DisableAntiforgery();

        api.MapPost("/kb/sources/text", async (NoClueDb db, KbReader reader, KbTextRequest req) =>
        {
            var text = (req.Text ?? "").Replace("\r\n", "\n").Trim();
            if (text.Length < 20) return Results.BadRequest(new { message = "Paste at least a sentence or two." });
            if (text.Length > MaxPastedChars) return Results.BadRequest(new { message = "The text is too long to paste. Upload it as a file." });
            var title = string.IsNullOrWhiteSpace(req.Title) ? "Pasted text " + DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm") : req.Title.Trim();
            var src = new KbSource
            {
                FileName = title, ContentType = "text/plain", SizeBytes = Encoding.UTF8.GetByteCount(text),
                Text = text, UploadedBy = req.UploadedBy?.Trim() ?? "",
            };
            db.KbSources.Add(src);
            await db.SaveChangesAsync();
            reader.Start(src.Id);
            return Results.Ok((await ViewsAsync(db, reader, src.Id)).Single());
        });

        api.MapGet("/kb/sources/{id:int}", async (NoClueDb db, KbReader reader, int id) =>
        {
            var view = (await ViewsAsync(db, reader, id)).SingleOrDefault();
            if (view is null) return Results.NotFound();
            var text = await db.KbSources.Where(s => s.Id == id).Select(s => s.Text).FirstAsync();
            var suggestions = await db.KbSuggestions.AsNoTracking().Where(s => s.SourceId == id).OrderBy(s => s.Id).ToListAsync();
            return Results.Ok(new KbSourceDetail(view, text, suggestions));
        });

        // Read the document again (after a failure, or to get fresh suggestions). Decided suggestions stay.
        api.MapPost("/kb/sources/{id:int}/read", async (NoClueDb db, KbReader reader, int id) =>
        {
            var src = await db.KbSources.FindAsync(id);
            if (src is null) return Results.NotFound();
            if (reader.IsRunning(id)) return Results.Conflict(new { message = "This document is being read right now." });
            src.Status = KbSourceStatus.Reading;
            src.Error = null;
            await db.SaveChangesAsync();
            reader.Start(id);
            return Results.Ok((await ViewsAsync(db, reader, id)).Single());
        });

        // Removes the upload and its open suggestions. Entries already approved stay in the knowledge base.
        api.MapDelete("/kb/sources/{id:int}", async (NoClueDb db, KbReader reader, int id) =>
        {
            if (reader.IsRunning(id)) return Results.Conflict(new { message = "This document is being read right now." });
            var src = await db.KbSources.FindAsync(id);
            if (src is null) return Results.NotFound();
            await db.KbSuggestions.Where(s => s.SourceId == id).ExecuteDeleteAsync();
            db.KbSources.Remove(src);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        api.MapPost("/kb/suggestions/{id:int}/approve", async (NoClueDb db, int id, KbApproveRequest req) =>
        {
            var s = await db.KbSuggestions.FindAsync(id);
            if (s is null) return Results.NotFound();
            if (s.Status == KbSuggestionStatus.Approved) return Results.Conflict(new { message = "This entry is already approved." });
            if (req.Title is not null && req.Title.Trim().Length == 0) return Results.BadRequest(new { message = "The title cannot be empty." });
            if (req.Content is not null && req.Content.Trim().Length == 0) return Results.BadRequest(new { message = "The text cannot be empty." });
            if (req.Title is not null) s.Title = req.Title.Trim();
            if (req.Content is not null) s.Content = req.Content.Trim();
            if (req.Scope is not null) s.Scope = req.Scope.Trim();
            if (req.AsOf is not null) s.AsOf = req.AsOf;
            else if (req.ClearAsOf) s.AsOf = null;
            if (req.ValidUntil is not null) s.ValidUntil = req.ValidUntil;
            else if (req.ClearValidUntil) s.ValidUntil = null;
            if (s.Kind != KbKind.Reference && (req.Area is not null || req.Topic is not null))
            {
                var area = KbAreas.Find(req.Area ?? s.Area);
                if (area is null || area.Key == "references") return Results.BadRequest(new { message = $"Unknown area '{req.Area}'." });
                var topic = (req.Topic ?? (area.Key == s.Area ? s.Topic : "")).Trim();
                if (topic.Length > 0 && area.Topics.All(t => t.Key != topic)) return Results.BadRequest(new { message = $"Area '{area.Key}' has no topic '{topic}'." });
                s.Area = area.Key;
                s.Topic = topic;
            }
            if (req.AsNew) s.MatchReplaces = false;
            var src = await db.KbSources.FindAsync(s.SourceId);
            await ApproveAsync(db, s, src, req.Author, req.ReferenceApproved ?? false);
            await CloseSourceAsync(db, s.SourceId);
            return Results.Ok(s);
        });

        api.MapPost("/kb/suggestions/{id:int}/reject", async (NoClueDb db, int id, AuthorRequest req) =>
        {
            var s = await db.KbSuggestions.FindAsync(id);
            if (s is null) return Results.NotFound();
            if (s.Status == KbSuggestionStatus.Approved) return Results.Conflict(new { message = "This entry is already in the knowledge base. Remove it there." });
            s.Status = KbSuggestionStatus.Rejected;
            s.DecidedBy = req.Author?.Trim() ?? "";
            s.DecidedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            await CloseSourceAsync(db, s.SourceId);
            return Results.Ok(s);
        });

        // Puts a skipped entry back on the review list.
        api.MapPost("/kb/suggestions/{id:int}/restore", async (NoClueDb db, int id) =>
        {
            var s = await db.KbSuggestions.FindAsync(id);
            if (s is null) return Results.NotFound();
            if (s.Status != KbSuggestionStatus.Rejected) return Results.Conflict(new { message = "Only a skipped entry can be restored." });
            s.Status = KbSuggestionStatus.Proposed;
            s.DecidedBy = "";
            s.DecidedAt = null;
            await db.SaveChangesAsync();
            await CloseSourceAsync(db, s.SourceId);
            return Results.Ok(s);
        });

        // Approves every open entry the engine verified (quote and numbers found) that is new to the knowledge base.
        // Entries with a warning, and those that change an existing entry, are left for the person to look at.
        api.MapPost("/kb/sources/{id:int}/approve-verified", async (NoClueDb db, int id, AuthorRequest req) =>
        {
            var src = await db.KbSources.FindAsync(id);
            if (src is null) return Results.NotFound();
            var open = await db.KbSuggestions.Where(s => s.SourceId == id && s.Status == KbSuggestionStatus.Proposed
                && s.Warning == null && s.Match == KbMatch.New).OrderBy(s => s.Id).ToListAsync();
            foreach (var s in open) await ApproveAsync(db, s, src, req.Author, referenceApproved: false);
            await CloseSourceAsync(db, id);
            return Results.Ok(new { approved = open.Count });
        });

        api.MapGet("/kb/overview", async (NoClueDb db) => await OverviewAsync(db));

        return api;
    }

    private static async Task<List<KbSourceView>> ViewsAsync(NoClueDb db, KbReader reader, int? id)
    {
        var sources = await db.KbSources.AsNoTracking().Where(s => id == null || s.Id == id).OrderByDescending(s => s.Id)
            .Select(s => new { s.Id, s.FileName, s.SizeBytes, s.PageCount, TextLength = s.Text.Length, s.UploadedBy, s.CreatedAt, s.Status, s.Summary, s.Error })
            .ToListAsync();
        var counts = await db.KbSuggestions.AsNoTracking().Where(s => id == null || s.SourceId == id)
            .GroupBy(s => new { s.SourceId, s.Status }).Select(g => new { g.Key.SourceId, g.Key.Status, N = g.Count() }).ToListAsync();
        int Count(int sourceId, string status) => counts.FirstOrDefault(c => c.SourceId == sourceId && c.Status == status)?.N ?? 0;
        return sources.Select(s =>
        {
            // "reading" with no reader at work: the app restarted in the middle. The person can start it again.
            var interrupted = s.Status == KbSourceStatus.Reading && !reader.IsRunning(s.Id);
            // times are stored in UTC; say so, or the browser reads them as local time
            return new KbSourceView(s.Id, s.FileName, s.SizeBytes, s.PageCount, s.TextLength, s.UploadedBy, DateTime.SpecifyKind(s.CreatedAt, DateTimeKind.Utc),
                interrupted ? KbSourceStatus.Failed : s.Status, s.Summary, interrupted ? "Reading was interrupted. Start it again." : s.Error,
                Count(s.Id, KbSuggestionStatus.Proposed), Count(s.Id, KbSuggestionStatus.Known), Count(s.Id, KbSuggestionStatus.Approved), Count(s.Id, KbSuggestionStatus.Rejected));
        }).ToList();
    }

    /// <summary>A source is done when nothing waits for a decision, and back in review when something does again.</summary>
    private static async Task CloseSourceAsync(NoClueDb db, int sourceId)
    {
        var src = await db.KbSources.FindAsync(sourceId);
        if (src is null || src.Status is not (KbSourceStatus.Review or KbSourceStatus.Done)) return;
        var open = await db.KbSuggestions.AnyAsync(s => s.SourceId == sourceId && s.Status == KbSuggestionStatus.Proposed);
        src.Status = open ? KbSourceStatus.Review : KbSourceStatus.Done;
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Writes the suggestion into the knowledge base: a fact or text as a KbDocument, a reference as a KbProject. When it
    /// matches an existing record of the same kind, that record is updated in place, so refs in older proposals stay valid.
    /// </summary>
    private static async Task ApproveAsync(NoClueDb db, KbSuggestion s, KbSource? src, string? author, bool referenceApproved)
    {
        var who = author?.Trim() ?? "";
        var matchId = s.MatchReplaces && s.MatchRef is { } mr && int.TryParse(mr[(mr.IndexOf(':') + 1)..], out var n) ? n : (int?)null;
        var source = src is null ? null : src.FileName + (s.Page > 0 ? $" p.{s.Page}" : "");

        if (s.Kind == KbKind.Reference)
        {
            var p = matchId is { } pid ? await db.KbProjects.FindAsync(pid) : null;
            if (p is null) db.KbProjects.Add(p = new KbProject());
            p.Name = s.Title;
            p.Summary = s.Content;
            if (s.Customer.Length > 0) p.Customer = s.Customer;
            if (s.Industry.Length > 0) p.Industry = s.Industry;
            if (s.Year is { } y) p.Year = y;
            if (s.Technologies.Count > 0) p.Technologies = s.Technologies;
            if (s.Outcome.Length > 0) p.Outcome = s.Outcome;
            p.ReferenceApproved = p.ReferenceApproved || referenceApproved;   // naming a customer in bids needs their consent
            await db.SaveChangesAsync();
            s.TargetRef = $"kb_project:{p.Id}";
        }
        else
        {
            var area = KbAreas.Find(s.Area);
            var d = matchId is { } did ? await db.KbDocuments.FindAsync(did) : null;
            if (d is null) db.KbDocuments.Add(d = new KbDocument());
            d.Type = s.Kind == KbKind.Fact ? KbDocument.Fact : s.DocType;
            d.Title = s.Title;
            d.Content = s.Content;
            d.Tags = (area?.Tags ?? []).Concat(s.Topic.Length > 0 ? [s.Topic] : []).Concat(d.Type == KbDocument.Fact ? [KbDocument.Fact] : []).Distinct().ToList();
            d.ValidUntil = s.ValidUntil;
            d.Approved = true;
            d.Owner = who;
            d.Area = s.Area;
            d.Topic = s.Topic.Length > 0 ? s.Topic : null;
            d.Scope = s.Scope.Length > 0 ? s.Scope : null;
            d.AsOf = s.AsOf;
            d.SourceId = src?.Id;
            d.Source = source;
            d.SourceQuote = s.Quote.Length > 0 ? s.Quote : null;
            await db.SaveChangesAsync();
            s.TargetRef = $"kb_document:{d.Id}";
        }
        s.Status = KbSuggestionStatus.Approved;
        s.DecidedBy = who;
        s.DecidedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    /// <summary>What the knowledge base holds per area, and which topics of the checklist nothing covers yet.</summary>
    private static async Task<KbOverview> OverviewAsync(NoClueDb db)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var docs = await db.KbDocuments.AsNoTracking().OrderBy(d => d.Id).ToListAsync();
        var projects = await db.KbProjects.AsNoTracking().OrderByDescending(p => p.Year).ThenBy(p => p.Id).ToListAsync();
        var experts = await db.Experts.AsNoTracking().OrderBy(e => e.Name).ToListAsync();
        var filed = docs.Select(d => (Doc: d, Place: KbAreas.Of(d))).ToList();

        var areas = KbAreas.All.Select(a =>
        {
            var mine = filed.Where(f => f.Place.Area == a.Key).ToList();
            var entries = mine.Select(f => new KbEntryView($"kb_document:{f.Doc.Id}", f.Doc.Type, f.Doc.Title, EventWriter.Trim(f.Doc.Content.Trim(), 320),
                f.Doc.Scope, f.Doc.AsOf, f.Doc.ValidUntil, f.Doc.ValidUntil is { } v && v < today, f.Doc.Source)).ToList();
            if (a.Key == "references")
                entries.InsertRange(0, projects.Select(p => new KbEntryView($"kb_project:{p.Id}", "project", p.Name,
                    EventWriter.Trim($"{p.Customer} · {p.Industry} · {p.Year}. {p.Summary}", 320), null, null, null, false, null)));
            if (a.Key == "people")
                entries.InsertRange(0, experts.Select(e => new KbEntryView($"expert:{e.Id}", "expert", e.Name,
                    EventWriter.Trim($"{e.RoleTitle} · {e.Team} · {e.Location}. {e.Bio}", 320), null, null, null, false, null)));
            var topics = a.Topics.Select(t => new KbTopicView(t.Key, t.Label, mine.Any(f => f.Place.Topic == t.Key))).ToList();
            return new KbAreaView(a.Key, a.Title, a.Hint, a.Priority, entries.Count, a.Target, topics, entries);
        }).ToList();

        var toReview = await db.KbSuggestions.CountAsync(s => s.Status == KbSuggestionStatus.Proposed);
        return new KbOverview(areas, toReview);
    }
}
