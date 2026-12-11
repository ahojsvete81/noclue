using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using NoClue.Api.Data;

namespace NoClue.Api.Agents;

/// <summary>
/// Reads an uploaded company document (KbSource) and proposes knowledge-base entries (KbSuggestion). The model only
/// proposes: the engine checks every quote and number against the document text, compares with what the knowledge
/// base already holds, and a person approves each entry before any proposal can use it.
/// </summary>
public sealed partial class KbReader(IServiceScopeFactory scopes, ILlmClient llm, IHostApplicationLifetime life, ILogger<KbReader> log)
{
    private const int PartSize = 45_000;     // characters of the document per model call
    private const int MaxParts = 6;
    private const int MaxKnownEntries = 250;   // existing entries listed for the "already known?" comparison
    private const string Tool = "submit_entries";

    private readonly ConcurrentDictionary<int, bool> _running = new();
    private readonly SemaphoreSlim _gate = new(2);

    public bool IsRunning(int sourceId) => _running.ContainsKey(sourceId);

    /// <summary>Starts reading in the background. False when this source is already being read.</summary>
    public bool Start(int sourceId)
    {
        if (!_running.TryAdd(sourceId, true)) return false;
        _ = Task.Run(async () =>
        {
            var ct = life.ApplicationStopping;
            try
            {
                await _gate.WaitAsync(ct);
                try { await RunAsync(sourceId, ct); }
                finally { _gate.Release(); }
            }
            catch (Exception ex)
            {
                log.LogError(ex, "Reading knowledge source {Id} failed", sourceId);
                await FailAsync(sourceId, ex is HttpRequestException or InvalidOperationException ? ex.Message : "The document could not be read. Try again.");
            }
            finally { _running.TryRemove(sourceId, out _); }
        });
        return true;
    }

    private async Task FailAsync(int sourceId, string message)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<NoClueDb>();
            if (await db.KbSources.FindAsync(sourceId) is not { } src) return;
            src.Status = KbSourceStatus.Failed;
            src.Error = EventWriter.Trim(message, 500);
            await db.SaveChangesAsync();
        }
        catch (Exception ex) { log.LogWarning(ex, "Could not mark knowledge source {Id} as failed", sourceId); }
    }

    private async Task RunAsync(int sourceId, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NoClueDb>();
        var src = await db.KbSources.FirstOrDefaultAsync(s => s.Id == sourceId, ct);
        if (src is null) return;

        // A second reading replaces what nobody decided yet; decided suggestions stay.
        await db.KbSuggestions.Where(s => s.SourceId == sourceId && (s.Status == KbSuggestionStatus.Proposed || s.Status == KbSuggestionStatus.Known)).ExecuteDeleteAsync(ct);
        var decided = await db.KbSuggestions.AsNoTracking().Where(s => s.SourceId == sourceId).ToListAsync(ct);

        var known = await KnownEntries.LoadAsync(db, ct);
        var parts = Split(src.Text).ToList();
        var truncated = parts.Count > MaxParts;
        if (truncated) parts = parts.Take(MaxParts).ToList();

        var entries = new List<KbSuggestion>();
        var summary = "";
        for (var i = 0; i < parts.Count; i++)
        {
            var (partSummary, partEntries) = await ReadPartAsync(src, parts[i], i + 1, parts.Count, known, entries, ct);
            if (summary.Length == 0) summary = partSummary;
            foreach (var e in partEntries)
                if (!entries.Concat(decided).Any(x => SameEntry(x, e))) entries.Add(e);
        }

        foreach (var e in entries) e.SourceId = sourceId;
        db.KbSuggestions.AddRange(entries);
        src.Summary = EventWriter.Trim(summary, 400);
        src.ReadAt = DateTime.UtcNow;
        src.Error = truncated ? $"The document is long: only the first {MaxParts * PartSize / 1000}k characters were read." : null;
        src.Status = entries.Any(e => e.Status == KbSuggestionStatus.Proposed) ? KbSourceStatus.Review : KbSourceStatus.Done;
        await db.SaveChangesAsync(ct);
    }

    private static bool SameEntry(KbSuggestion a, KbSuggestion b)
        => a.Kind == b.Kind && (KnowledgeSearch.Fold(a.Title) == KnowledgeSearch.Fold(b.Title) || KnowledgeSearch.NormWs(a.Content) == KnowledgeSearch.NormWs(b.Content));

    /// <summary>The document in parts of about <see cref="PartSize"/> characters, cut on paragraph boundaries; "[page N]" markers stay.</summary>
    private static IEnumerable<string> Split(string text)
    {
        if (text.Length <= PartSize) { yield return text; yield break; }
        var sb = new StringBuilder();
        foreach (var (page, passage) in KnowledgeSearch.Passages(text, 2000))
        {
            if (sb.Length > 0 && sb.Length + passage.Length > PartSize) { yield return sb.ToString(); sb.Clear(); }
            // a part that starts in the middle of a page still tells which page it is
            if (sb.Length == 0 && page > 0 && !passage.StartsWith("[page ", StringComparison.Ordinal)) sb.Append($"[page {page}]\n");
            if (sb.Length > 0) sb.Append("\n\n");
            sb.Append(passage);
        }
        if (sb.Length > 0) yield return sb.ToString();
    }

    // ---------- the model call ----------

    private const string SystemPrompt = """
You are the knowledge-base librarian of Proposal Manager, a tool that writes tender proposals (bids) for our company group.
You read ONE document that our own company provided (a company profile, annual report, certificate, reference sheet, CV,
contract terms, service description, price list, ...) and extract what future proposals can reuse. A person reviews every
entry next to your quote before it is used, so each entry must be easy to check.

Three kinds of entries
- fact: ONE checkable statement about our company: a number, a name, a date, a certificate, a partner status, a standard
  position or term. content = one or two full sentences that stand alone: who, what, how much, as of when
  (e.g. "IPS s.r.o. had 182 employees as of 31 December 2025."). A clear "we do not have it" is a fact too
  ("IPS holds no ISO 9001 certificate; an ISO 27001 audit is planned for Q3 2027.").
- reference: ONE past project for a customer. title = project name, content = 2-5 sentences (the problem, what we built,
  for whom), plus customer, industry, year (the year it finished or the latest year named), technologies, outcome.
- text: a passage worth keeping whole because proposals reuse its wording: a company profile paragraph, a delivery
  approach, governance, support terms, a CV, a template, a declaration. content = the passage copied faithfully from the
  document (markdown, original language, not rewritten or summarised), at most about 4000 characters. docType says what it is.

Rules
- Only what the document says. Never add, round, convert, translate figures or guess. No outside knowledge.
- quote: a verbatim excerpt of the document (about 10 to 300 characters) that proves the entry and contains its key
  figure or name. Copy it character by character, in the original language, from one place (no "..." joins). The engine
  searches for the quote in the document; an entry whose quote is not found gets a warning for the reviewer.
- Numbers in title and content are written with the same digits as in the document.
- asOf: the date the statement was true (yyyy-MM-dd; for a year or period use its last day), when the document gives it.
  validUntil: the expiry date (certificate, insurance, price list), when the document gives it. Otherwise leave empty.
- scope: the legal entity or group the entry is about, named as in the document ("IPS s.r.o.", "Ardelin Group"). Empty when unclear.
- area and topic: choose from the catalogue below. topic is empty when none fits.
- title: short and specific, in English ("Annual turnover 2025", "ISO 27001 certificate", "Payment terms").
  Facts and reference summaries are written in English with names and legal terms as in the document; texts stay in
  their original language.
- When the catalogue lists separate topics (for example registration_number and vat), make a separate fact for each.
- The knowledge base already holds the entries listed below. Compare like with like only: a fact with a listed fact, a
  reference with a listed past project, a text with a listed text. When your entry says the same as one of them, set
  existingRef to its ref and relation "same". When it is about the same thing but differs (a newer number, a changed
  term, a renewed certificate, a newer version of the same text), set existingRef and relation "changed". Otherwise
  leave both empty.
- Leave out: marketing phrases without checkable content, other companies' internal data, page headers and footers,
  and anything one of your other entries already covers. One fact per entry, but do not split one fact into several.
  Prefer fewer solid entries over many weak ones: at most 40 for this part of the document.
- Leave out internal matters that must never reach a client: internal strategy, budgets and investment plans, internal
  KPIs and targets, sales and marketing plans, internal governance, salaries. Leave out personal contact details (phone
  numbers, e-mail addresses) of individual people.
- A customer project shown only by its logo or name, without what we did, is no reference entry.
- Slides lose their layout in this text: on a timeline or diagram the years, numbers and labels can come out as separate
  lists. Pair a year or number with a label only when the text puts them together in one phrase; otherwise leave the
  year out of the entry (the reviewer adds it from the slide) and say in content that the year is not given.
- If the document is clearly not about our company (for example a client's tender or RFP), return no entries and say so in summary.
Call submit_entries once with everything.
""";

    private static readonly string Schema = """
{"type":"object","properties":{
 "summary":{"type":"string","description":"One sentence: what this document is and which company it is about."},
 "entries":{"type":"array","items":{"type":"object","properties":{
   "kind":{"type":"string","enum":["fact","reference","text"]},
   "area":{"type":"string","enum":[__AREAS__]},
   "topic":{"type":"string","description":"topic key of the area from the catalogue, or empty"},
   "title":{"type":"string"},
   "content":{"type":"string"},
   "scope":{"type":"string"},
   "asOf":{"type":"string","description":"yyyy-MM-dd or empty"},
   "validUntil":{"type":"string","description":"yyyy-MM-dd or empty"},
   "quote":{"type":"string","description":"verbatim excerpt of the document that proves the entry"},
   "docType":{"type":"string","enum":[__TYPES__],"description":"text entries only"},
   "customer":{"type":"string","description":"reference entries only"},
   "industry":{"type":"string","description":"reference entries only"},
   "year":{"type":"integer","description":"reference entries only"},
   "technologies":{"type":"array","items":{"type":"string"},"description":"reference entries only"},
   "outcome":{"type":"string","description":"reference entries only: results, measurable when the document says so"},
   "existingRef":{"type":"string","description":"ref of the existing knowledge-base entry about the same thing, or empty"},
   "relation":{"type":"string","enum":["","same","changed"]}},
  "required":["kind","area","title","content","quote"]}}},
 "required":["summary","entries"]}
"""
        .Replace("__AREAS__", string.Join(",", KbAreas.All.Select(a => $"\"{a.Key}\"")))
        .Replace("__TYPES__", string.Join(",", KbAreas.TextTypes.Select(t => $"\"{t}\"")));

    private static readonly string Catalogue = string.Join("\n", KbAreas.All.Select(a =>
        $"- {a.Key}: {a.Title}. {a.Hint}" + (a.Topics.Length > 0 ? " Topics: " + string.Join(", ", a.Topics.Select(t => $"{t.Key} ({t.Label})")) : "")));

    private async Task<(string Summary, List<KbSuggestion> Entries)> ReadPartAsync(KbSource src, string part, int index, int count,
        KnownEntries known, List<KbSuggestion> earlier, CancellationToken ct)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Today is {DateTime.UtcNow:yyyy-MM-dd}.");
        sb.AppendLine("Catalogue of areas and topics:");
        sb.AppendLine(Catalogue);
        sb.AppendLine();
        sb.AppendLine(known.Lines.Count == 0 ? "The knowledge base is empty." : $"Entries the knowledge base already holds ({known.Lines.Count}):");
        foreach (var line in known.Lines) sb.AppendLine(line);
        if (earlier.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Already extracted from earlier parts of this document (do not repeat them):");
            foreach (var e in earlier) sb.AppendLine($"- {e.Title}");
        }
        sb.AppendLine();
        sb.AppendLine($"Document \"{src.FileName}\"" + (count > 1 ? $", part {index} of {count}" : "") + (src.PageCount > 0 ? $" ({src.PageCount} pages; \"[page N]\" marks where a page starts and is not part of the text)" : "") + ":");
        sb.AppendLine("<<<");
        sb.AppendLine(part);
        sb.AppendLine(">>>");

        var messages = new List<LlmMessage> { new("system", SystemPrompt), new("user", sb.ToString()) };
        var tools = new List<LlmToolDef> { new(Tool, "Submit the entries extracted from the document. Ends the run.", Schema) };

        // First answer: entries that pass the engine's checks are kept. The model gets one chance to correct the others
        // (or drop them); what still fails then goes to the reviewer with a warning.
        var summary = "";
        var kept = new List<KbSuggestion>();
        var flagged = new List<KbSuggestion>();
        for (var attempt = 1; ; attempt++)
        {
            var final = attempt >= 2;
            var resp = await llm.ChatAsync(messages, tools, Tool, ct, "low");
            var call = resp.ToolCalls.FirstOrDefault(c => c.Name == Tool);
            var errors = new List<string>();
            List<KbSuggestion>? entries = null;
            if (call is null) errors.Add($"call the tool {Tool} with the entries");
            else
                try
                {
                    using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(call.ArgumentsJson) ? "{}" : call.ArgumentsJson);
                    if (summary.Length == 0) summary = AgentLoop.Str(doc.RootElement, "summary").Trim();
                    entries = Validate(doc.RootElement, src, known, errors);
                }
                catch (JsonException)
                {
                    errors.Add("the arguments were not valid JSON (possibly cut off); submit fewer and shorter entries");
                }

            if (entries is not null)
            {
                flagged.Clear();   // a second answer replaces the entries it was asked to correct
                foreach (var e in entries.Where(e => !kept.Any(x => SameEntry(x, e))))
                    (e.Warning is null || final ? kept : flagged).Add(e);
                if (errors.Count == 0 || final) return (summary, kept);
            }
            else if (final)
            {
                if (kept.Count + flagged.Count == 0) throw new InvalidOperationException("The AI did not return a usable result for this document. Try again.");
                return (summary, [.. kept, .. flagged]);
            }

            messages.Add(new LlmMessage("assistant", resp.Content, resp.ToolCalls.Count > 0 ? resp.ToolCalls : null));
            var feedback = (entries is not null
                    ? "These entries failed the engine's check against the document. Call the tool again with ONLY these entries, corrected; " +
                      "leave an entry out when the document does not support it. Do not repeat the other entries.\n"
                    : "Fix this and call the tool again with the complete list of entries:\n")
                + string.Join("\n", errors.Select(e => "- " + e));
            if (resp.ToolCalls.Count == 0) messages.Add(new LlmMessage("user", feedback));
            else
                foreach (var tc in resp.ToolCalls)
                    messages.Add(new LlmMessage("tool", tc.Id == (call ?? resp.ToolCalls[0]).Id ? feedback : "Ignored.", ToolCallId: tc.Id));
        }
    }

    // ---------- validation: what the engine checks itself ----------

    private static List<KbSuggestion> Validate(JsonElement a, KbSource src, KnownEntries known, List<string> errors)
    {
        var list = new List<KbSuggestion>();
        var sourceNumbers = SourceNumbers(src.Text);
        if (a.TryGetProperty("entries", out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var e in arr.EnumerateArray())
            {
                if (e.ValueKind != JsonValueKind.Object) continue;
                var title = AgentLoop.Str(e, "title").Trim();
                var content = AgentLoop.Str(e, "content").Trim();
                if (title.Length == 0 || content.Length == 0) continue;
                var kind = AgentLoop.Str(e, "kind").Trim();
                if (!KbKind.All.Contains(kind)) kind = KbKind.Fact;
                var docType = AgentLoop.Str(e, "docType").Trim();
                if (kind == KbKind.Text && !KbAreas.TextTypes.Contains(docType)) docType = "method";
                var area = AgentLoop.Str(e, "area").Trim();
                if (kind == KbKind.Reference) area = "references";
                var areaDef = KbAreas.Find(area) ?? KbAreas.Find(KbAreas.Default(kind, docType))!;
                var topic = AgentLoop.Str(e, "topic").Trim();

                var s = new KbSuggestion
                {
                    Kind = kind,
                    Area = areaDef.Key,
                    Topic = areaDef.Topics.Any(t => t.Key == topic) ? topic : "",
                    Title = EventWriter.Trim(title, 200),
                    Content = EventWriter.Trim(content, kind == KbKind.Text ? 8000 : 1500),
                    Scope = EventWriter.Trim(AgentLoop.Str(e, "scope").Trim(), 200),
                    AsOf = Date(AgentLoop.Str(e, "asOf")),
                    ValidUntil = Date(AgentLoop.Str(e, "validUntil")),
                    DocType = kind == KbKind.Text ? docType : "",
                    Quote = AgentLoop.Str(e, "quote").Trim(),
                };
                if (kind == KbKind.Reference)
                {
                    s.Customer = EventWriter.Trim(AgentLoop.Str(e, "customer").Trim(), 200);
                    s.Industry = EventWriter.Trim(AgentLoop.Str(e, "industry").Trim(), 200);
                    s.Year = e.TryGetProperty("year", out var y) && y.ValueKind == JsonValueKind.Number && y.TryGetInt32(out var yy) && yy is > 1950 and < 2100 ? yy : null;
                    s.Technologies = e.TryGetProperty("technologies", out var t) && t.ValueKind == JsonValueKind.Array
                        ? t.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!.Trim()).Where(x => x.Length > 0).Distinct().Take(20).ToList()
                        : [];
                    s.Outcome = EventWriter.Trim(AgentLoop.Str(e, "outcome").Trim(), 1500);
                    if (s.Year is { } yr && !sourceNumbers.Has(yr.ToString(CultureInfo.InvariantCulture))) s.Year = null;   // a year the document does not name is a guess
                }

                // 1. the quote must be in the document, word for word
                var page = QuotePage(src.Text, s.Quote);
                if (page is null)
                {
                    s.Warning = "The quote was not found in the document word for word. Check this entry against the document.";
                    errors.Add($"entry \"{s.Title}\": the quote is not in the document verbatim; copy it exactly from one place");
                }
                else s.Page = page.Value;

                // 2. every number of a fact or reference must be in the document (texts are copied passages)
                if (kind != KbKind.Text)
                {
                    var missing = NumberTokens($"{s.Title} {s.Content} {s.Outcome}").Where(n => !sourceNumbers.Has(n.Digits)).Select(n => n.Raw).Distinct().ToList();
                    if (missing.Count > 0)
                    {
                        s.Warning ??= $"The document does not contain {(missing.Count == 1 ? "the number" : "the numbers")} {string.Join(", ", missing)}. Check this entry against the document.";
                        errors.Add($"entry \"{s.Title}\": {string.Join(", ", missing)} not found in the document; use the figures exactly as written, do not convert or calculate");
                    }
                }

                // 3. what the knowledge base already says
                var existingRef = AgentLoop.Str(e, "existingRef").Trim();
                var relation = AgentLoop.Str(e, "relation").Trim();
                // Only like with like (the model saw facts and projects in full, longer texts as an excerpt), so an
                // approved match can always update the existing record in place.
                var recordKind = kind == KbKind.Reference ? "kb_project" : kind == KbKind.Fact ? KbDocument.Fact : docType;
                if (existingRef.Length > 0 && relation is KbMatch.Same or KbMatch.Changed && known.Find(existingRef) is { } k && k.RecordKind == recordKind)
                {
                    // "same" is the engine's call too: a number the existing entry does not have means the value changed
                    var sameNumbers = NumberTokens($"{s.Content} {s.Outcome}").All(n => k.Numbers.Has(n.Digits));
                    s.Match = relation == KbMatch.Same && (sameNumbers || kind == KbKind.Text) ? KbMatch.Same : KbMatch.Changed;
                    s.MatchRef = k.Ref;
                    s.MatchNote = k.Note;
                    s.MatchReplaces = true;
                    if (s.Match == KbMatch.Same) s.Status = KbSuggestionStatus.Known;
                }
                else if (kind == KbKind.Reference && known.FindProject(s.Title, s.Customer) is { } kp)
                {
                    s.Match = KbMatch.Changed;   // the person compares; approving updates the project in place
                    s.MatchRef = kp.Ref;
                    s.MatchNote = kp.Note;
                    s.MatchReplaces = true;
                }

                if (!list.Any(x => SameEntry(x, s))) list.Add(s);
            }
        return list.Count > 60 ? list.Take(60).ToList() : list;
    }

    private static DateOnly? Date(string s)
        => DateOnly.TryParseExact(s.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d.Year is > 1950 and < 2100 ? d : null;

    [GeneratedRegex(@"\[page (\d+)\]\n?")]
    private static partial Regex PageMarkRx();

    /// <summary>The page the quote is on (0 = found, page unknown), or null when the document does not contain it.</summary>
    public static int? QuotePage(string text, string quote)
    {
        if (string.IsNullOrWhiteSpace(quote)) return null;
        var marks = PageMarkRx().Matches(text);
        if (marks.Count == 0) return KnowledgeSearch.ContainsQuote(text, quote) ? 0 : null;
        for (var i = 0; i < marks.Count; i++)
        {
            var start = marks[i].Index + marks[i].Length;
            var end = i + 1 < marks.Count ? marks[i + 1].Index : text.Length;
            if (KnowledgeSearch.ContainsQuote(text[start..end], quote)) return int.Parse(marks[i].Groups[1].Value);
        }
        // a quote that runs over a page break
        return KnowledgeSearch.ContainsQuote(PageMarkRx().Replace(text, " "), quote) ? 0 : null;
    }

    [GeneratedRegex(@"\d(?:[\d.,'   ]*\d)?")]
    private static partial Regex NumberRx();

    [GeneratedRegex(@"\d+")]
    private static partial Regex DigitsRx();

    private static string Digits(string s) => string.Concat(s.Where(char.IsAsciiDigit));

    /// <summary>Numbers of at least two digits, as written and reduced to their digits ("1,250.50" → "125050").</summary>
    private static IEnumerable<(string Raw, string Digits)> NumberTokens(string s)
        => NumberRx().Matches(s).Select(m => (m.Value, Digits(m.Value))).Where(x => x.Item2.Length >= 2);

    private sealed record NumberSet(HashSet<string> Tokens, string AllDigits)
    {
        /// <summary>Written the same way, or (five digits and more) with other separators, e.g. "1 250 000" for "1,250,000".</summary>
        public bool Has(string digits) => Tokens.Contains(digits) || (digits.Length >= 5 && AllDigits.Contains(digits, StringComparison.Ordinal));
    }

    private static NumberSet SourceNumbers(string text)
    {
        var clean = PageMarkRx().Replace(text, " ");
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match m in NumberRx().Matches(clean))
        {
            set.Add(Digits(m.Value));
            foreach (Match run in DigitsRx().Matches(m.Value)) set.Add(run.Value);   // "31.12.2025" also gives 31, 12, 2025
        }
        return new NumberSet(set, Digits(clean));
    }

    // ---------- what the knowledge base already holds ----------

    /// <param name="RecordKind">"kb_project", or the document's type ("fact", "company_profile", ...).</param>
    /// <param name="Numbers">The numbers the existing entry states.</param>
    private sealed record Known(string Ref, string RecordKind, string Note, NumberSet Numbers);

    private sealed class KnownEntries
    {
        private readonly Dictionary<string, Known> _byRef = new(StringComparer.OrdinalIgnoreCase);
        public List<string> Lines { get; } = [];

        public Known? Find(string reference) => _byRef.GetValueOrDefault(reference.Trim().Trim('[', ']'));

        public static async Task<KnownEntries> LoadAsync(NoClueDb db, CancellationToken ct)
        {
            var k = new KnownEntries();
            // facts first: they are short and the most likely to be repeated or changed by a new document
            var docs = await db.KbDocuments.AsNoTracking().Where(d => d.Type != KbDocument.WinningSection).ToListAsync(ct);
            foreach (var d in docs.OrderBy(d => d.Type == KbDocument.Fact ? 0 : 1).ThenBy(d => d.Id).Take(MaxKnownEntries))
            {
                var reference = $"kb_document:{d.Id}";
                var fact = d.Type == KbDocument.Fact;
                k._byRef[reference] = new Known(reference, d.Type, $"{d.Title}: {OneLine(d.Content, 300)}", SourceNumbers($"{d.Title} {d.Content}"));
                k.Lines.Add(fact
                    ? $"- [{reference}] fact · {d.Title}{(string.IsNullOrEmpty(d.Scope) ? "" : $" · {d.Scope}")} — {OneLine(d.Content, 400)}"
                    : $"- [{reference}] text ({d.Type}) · {d.Title} — begins: {OneLine(d.Content, 160)}");
            }
            foreach (var p in await db.KbProjects.AsNoTracking().OrderBy(p => p.Id).Take(MaxKnownEntries).ToListAsync(ct))
            {
                var reference = $"kb_project:{p.Id}";
                var known = new Known(reference, "kb_project", $"{p.Name} · {p.Customer} · {p.Year}: {OneLine(p.Summary, 240)}",
                    SourceNumbers($"{p.Name} {p.Year} {p.Summary} {p.Outcome}"));
                k._byRef[reference] = known;
                k._projects.Add((NameWords(p.Name), Customer(p.Customer), known));
                k.Lines.Add($"- [{reference}] past project · {p.Name} · {p.Customer} · {p.Year}");
            }
            return k;
        }

        private readonly List<(HashSet<string> Name, string Customer, Known Known)> _projects = [];

        /// <summary>
        /// The engine's own duplicate check for references, because the model misses some: a past project with the same
        /// name, or with the same customer and a name that shares a word.
        /// </summary>
        public Known? FindProject(string name, string customer)
        {
            var words = NameWords(name);
            var cust = Customer(customer);
            if (words.Count == 0) return null;
            return _projects.FirstOrDefault(p => p.Name.SetEquals(words)).Known
                ?? _projects.FirstOrDefault(p => cust.Length > 0 && p.Customer == cust && p.Name.Overlaps(words)).Known;
        }

        private static HashSet<string> NameWords(string s) => KnowledgeSearch.Terms(s).ToHashSet(StringComparer.Ordinal);
        private static string Customer(string s) => KnowledgeSearch.NormWs(KnowledgeSearch.Fold(s)).Trim();

        private static string OneLine(string s, int max) => EventWriter.Trim(KnowledgeSearch.NormWs(s.Replace('\n', ' ')), max);
    }
}
