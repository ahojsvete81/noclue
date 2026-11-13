using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using NoClue.Api.Agents;

namespace NoClue.Api.Data;

// Section workspace W6: the annotated section editor. Merges what the backend knows about a section (placeholders,
// unsourced figures, requirement rows, the AI judge's findings, proposed changes, expectations) into paragraph-level
// data for the UI: a state per paragraph, highlighted spans inside its text, ghost blocks for what is missing and a
// summary for the status panel. Deterministic, no LLM. Contract: .appdoc/workspace/README.md ("W6").

public sealed record AnnotationsView(int SectionId, int Version, List<AnnotatedParagraph> Paragraphs, List<GhostBlock> Ghosts, AnnotationSummary Summary);

/// <param name="State">ok | partial | problem | changed (a proposed change waits for the expert)</param>
/// <param name="Text">the paragraph's markdown (<see cref="Paragraphs.Split"/>); span offsets are UTF-16 offsets into it</param>
/// <param name="ExpectationKeys">expectations this paragraph answers (done ones too)</param>
public sealed record AnnotatedParagraph(int Index, string? Heading, string Kind, string Text, string State, List<string> Reasons,
    List<AnnotationSpan> Spans, List<string> ExpectationKeys, ParagraphProposal? Proposal);

/// <param name="Id">unique within the response</param>
/// <param name="Kind">tbd | unsourced | requirement | finding | changed</param>
/// <param name="Severity">ok | warn | error | ai | info</param>
/// <param name="Detail">one more line for the popover (the finding, the requirement text, …)</param>
public sealed record AnnotationSpan(int Id, int Start, int End, string Kind, string Label, string Severity, string? Detail,
    string? QuestionId, string? ExpectationKey, int? FindingIndex);

/// <param name="Change">changed | removed</param>
/// <param name="After">the paragraph as the proposal would leave it (null when removed)</param>
public sealed record ParagraphProposal(int PatchId, string Origin, string Summary, string Change, string? After);

/// <param name="AfterParagraph">index of the paragraph the block follows; -1 = before the first paragraph</param>
/// <param name="Kind">missing | confirm | decision | proposed (a paragraph a proposed change would add)</param>
public sealed record GhostBlock(string Key, int AfterParagraph, string? Heading, string Kind, string Text, string? Detail, string Origin,
    int Points, string? ExpectationKey, string? Action, string? QuestionId, int? PatchId);

public sealed record OriginPoints(string Origin, string Label, int Points, int Done, int Partial);

public sealed record ParagraphCounts(int Ok, int Partial, int Problem, int Changed);

public sealed record LastChange(DateTime At, string ActorKind, string Actor, string Origin, string? Why, int Version);

/// <param name="State">idle | drafting | queued | working | scoring | improving</param>
public sealed record AiActivity(string State, string? Note, DateTime? Since);

/// <param name="PointsDone">expectation points in state done (all points sum to 100)</param>
/// <param name="Blocking">blocking gates that fail</param>
public sealed record AnnotationSummary(int PointsDone, int PointsPartial, int PointsOpen, List<OriginPoints> ByOrigin, List<Gate> Gates,
    int Blocking, ParagraphCounts Paragraphs, int Ghosts, int Placeholders, int UnsourcedFigures, int FindingsTotal, int FindingsAnchored,
    LastChange? LastChange, AiActivity Activity);

public static partial class Annotations
{
    public static class States
    {
        public const string Ok = "ok", Partial = "partial", Problem = "problem", Changed = "changed";
    }

    public static class Kinds
    {
        public const string Tbd = "tbd", Unsourced = "unsourced", Requirement = "requirement", Finding = "finding", Changed = "changed";
    }

    public static class Severities
    {
        public const string Ok = "ok", Warn = "warn", Error = "error", Ai = "ai", Info = "info";
    }

    /// <summary>Everything the annotation needs; loaded by the endpoint.</summary>
    public sealed record Input(Section Section, IReadOnlyList<Section> Outline, RfpBrief? Brief, ExpectationsView View,
        SectionAiScore? Score, IReadOnlyList<SectionPatch> ProposedPatches, SectionRevision? LastRevision, AiActivity Activity);

    public static AnnotationsView Build(Input input)
    {
        var s = input.Section;
        var paragraphs = Paragraphs.Split(s.Content);
        var nextId = 0;
        var spans = paragraphs.Select(_ => new List<AnnotationSpan>()).ToArray();
        var reasons = paragraphs.Select(_ => new List<string>()).ToArray();
        var keys = paragraphs.Select(_ => new List<string>()).ToArray();
        var severity = new int[paragraphs.Count];   // 0 ok · 1 partial · 2 problem
        var openQuestions = s.Questions.Where(q => q.Status == "open").ToList();
        var expectations = input.View.Expectations;

        void Raise(int p, int level, string reason)
        {
            severity[p] = Math.Max(severity[p], level);
            if (!reasons[p].Contains(reason)) reasons[p].Add(reason);
        }

        // 1. [TBD …] placeholders and figures without a source
        var placeholders = 0;
        var unsourced = 0;
        for (var p = 0; p < paragraphs.Count; p++)
        {
            var text = paragraphs[p].Text;
            var tbd = 0;
            var figs = 0;
            foreach (Match m in TbdRx().Matches(text))
            {
                if (FigureTbdRx().IsMatch(m.Value))
                {
                    figs++;
                    var fig = FigureBefore(text, m.Index);
                    var label = fig is null ? "figure without a source" : $"{fig.Value.Text} — no source";
                    var q = BestQuestion(openQuestions, fig?.Text + " " + Sentence(text, m.Index), fig?.Text);
                    if (fig is { } f)
                        spans[p].Add(new AnnotationSpan(nextId++, f.Start, f.Start + f.Text.Length, Kinds.Unsourced, label, Severities.Error,
                            "The figure check found no document (RFP, knowledge base, materials, answers) that backs this figure.", q?.Id, null, null));
                    spans[p].Add(new AnnotationSpan(nextId++, m.Index, m.Index + m.Length, Kinds.Unsourced, "no source", Severities.Error,
                        fig is null ? "A figure here has no source." : $"“{fig.Value.Text}” has no source.", q?.Id, null, null));
                }
                else
                {
                    tbd++;
                    var inner = m.Value.Trim('[', ']').Trim();
                    inner = Regex.Replace(inner, @"^TBD\s*:?\s*", "", RegexOptions.IgnoreCase);
                    var q = BestQuestion(openQuestions, inner + " " + Sentence(text, m.Index), null);
                    spans[p].Add(new AnnotationSpan(nextId++, m.Index, m.Index + m.Length, Kinds.Tbd,
                        inner.Length == 0 ? "placeholder" : Short(inner, 80), Severities.Warn, null, q?.Id, null, null));
                }
            }
            placeholders += tbd;
            unsourced += figs;
            if (figs > 0) Raise(p, 2, figs == 1 ? "1 figure without a source" : $"{figs} figures without a source");
            if (tbd > 0) Raise(p, 1, tbd == 1 ? "1 placeholder to fill" : $"{tbd} placeholders to fill");
        }

        // 2. requirement IDs: state pill from the compliance matrix (the holder's expectations, else the holder's rows)
        var reqs = RequirementStates(input, expectations);
        if (reqs.Count > 0)
        {
            var holder = Expectations.OwnsMatrix(s, input.Outline);
            for (var p = 0; p < paragraphs.Count; p++)
            {
                var text = paragraphs[p].Text;
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (Match m in ReqIdRx().Matches(text))
                {
                    if (!reqs.TryGetValue(m.Value, out var r)) continue;
                    var first = seen.Add(r.Id);
                    var sev = r.State switch
                    {
                        Expectations.States.Done => Severities.Ok,
                        Expectations.States.Missing when r.Must => Severities.Error,
                        _ => Severities.Warn,
                    };
                    var label = $"{r.Id}{(r.Priority is null ? "" : " " + r.Priority)} · {StateWord(r.State)}";
                    spans[p].Add(new AnnotationSpan(nextId++, m.Index, m.Index + m.Length, Kinds.Requirement, label, sev,
                        holder ? r.Detail : $"{r.Detail} · answered in {r.HolderTitle}", r.QuestionId, holder ? $"req:{r.Id}" : null, null));
                    if (!holder || !first) continue;
                    if (!keys[p].Contains($"req:{r.Id}")) keys[p].Add($"req:{r.Id}");
                    if (r.State == Expectations.States.Missing && r.Must) Raise(p, 2, $"{r.Id} MUST not answered");
                    else if (r.State != Expectations.States.Done) Raise(p, 1, $"{r.Id} {StateWord(r.State)}");
                }
                var open = reasons[p].Count(x => ReqReasonRx().IsMatch(x));
                if (open > 4)
                {
                    // a matrix table: summarise instead of listing every row
                    var must = reasons[p].Count(x => x.EndsWith("MUST not answered", StringComparison.Ordinal));
                    reasons[p].RemoveAll(x => ReqReasonRx().IsMatch(x));
                    if (must > 0) reasons[p].Add($"{must} MUST requirement{(must == 1 ? "" : "s")} not answered");
                    if (open - must > 0) reasons[p].Add($"{open - must} requirement row{(open - must == 1 ? "" : "s")} to confirm");
                }
            }
        }

        // 3. the AI judge's findings, anchored at their verbatim quote
        var findings = input.Score?.Findings ?? [];
        var anchored = 0;
        for (var f = 0; f < findings.Count; f++)
        {
            var fd = findings[f];
            if (string.IsNullOrWhiteSpace(fd.Quote)) continue;
            for (var p = 0; p < paragraphs.Count; p++)
            {
                if (Locate(paragraphs[p].Text, fd.Quote!) is not { } at) continue;
                var sev = fd.Kind is "compliance" or "missing-fact" ? Severities.Error : Severities.Warn;
                spans[p].Add(new AnnotationSpan(nextId++, at.Start, at.End, Kinds.Finding, FindingLabel(fd.Kind), sev, fd.Text, null, null, f));
                Raise(p, 1, $"AI judge: {Short(fd.Text, 90)}");
                anchored++;
                break;
            }
        }

        // 4. expectations: what each paragraph answers; open ones without a paragraph become ghost blocks
        var ghosts = new List<GhostBlock>();
        var headingLast = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var para in paragraphs) if (para.Heading is { } h) headingLast[h] = para.Index;
        var last = paragraphs.Count - 1;
        var matrix = paragraphs.Where(x => x.Kind == "table").OrderByDescending(x => ReqIdRx().Matches(x.Text).Count).FirstOrDefault();
        foreach (var e in expectations)
        {
            if (e.Origin is Expectations.Origins.Criterion or Expectations.Origins.Instruction) continue;
            if (e.Origin == Expectations.Origins.Requirement)
            {
                // rows in the text are spans (above); a requirement without any row is a ghost after the matrix
                if (e.Paragraph is not null || e.State == Expectations.States.Done) continue;
                var after = matrix?.Index ?? last;
                ghosts.Add(new GhostBlock(e.Key, after, after >= 0 ? paragraphs[after].Heading : null, "missing", Short(e.Text, 140),
                    "No row in the compliance matrix.", e.Origin, e.Points, e.Key, e.Action, e.QuestionId, null));
                continue;
            }
            var at = e.Paragraph ?? (e.State == Expectations.States.Missing ? null : BestParagraph(paragraphs, e.Text));
            if (at is { } pi && pi >= 0 && pi < paragraphs.Count && e.State != Expectations.States.Missing && e.Origin != Expectations.Origins.Ai)
            {
                if (!keys[pi].Contains(e.Key)) keys[pi].Add(e.Key);
                if (e.State == Expectations.States.Partial) Raise(pi, 1, $"to confirm: {Short(e.Text, 80)}");
                else if (e.State == Expectations.States.Decision) Raise(pi, 1, $"decision: {Short(e.Text, 80)}");
                continue;
            }
            if (e.State == Expectations.States.Done) continue;
            var place = BestParagraph(paragraphs, e.Text) ?? HeadingParagraph(headingLast, e.Text) ?? last;
            var kind = e.State switch
            {
                Expectations.States.Decision => "decision",
                Expectations.States.Partial => "confirm",
                _ => "missing",
            };
            ghosts.Add(new GhostBlock(e.Key, place, place >= 0 ? paragraphs[place].Heading : null, kind, Short(e.Text, 140),
                e.Evidence.Count > 0 ? $"{e.Evidence.Count} source{(e.Evidence.Count == 1 ? "" : "s")} so far" : null,
                e.Origin, e.Points, e.Key, e.Action, e.QuestionId, null));
        }

        // 5. proposed changes that wait for the expert (violet): which paragraphs they change, remove or add
        var proposals = new ParagraphProposal?[paragraphs.Count];
        foreach (var patch in input.ProposedPatches.Where(x => x.NewContent is not null && x.BaseVersion == s.Version).OrderByDescending(x => x.Id))
        {
            var next = Paragraphs.Split(patch.NewContent);
            var map = Paragraphs.Match(paragraphs, next);
            var matched = new int?[paragraphs.Count];
            for (var n = 0; n < next.Count; n++) if (map[n] >= 0) matched[map[n]] = n;
            var summary = Short(patch.Summary, 220);
            for (var o = 0; o < paragraphs.Count; o++)
            {
                if (proposals[o] is not null) continue;
                if (matched[o] is not { } n)
                    proposals[o] = new ParagraphProposal(patch.Id, patch.Origin, summary, "removed", null);
                else if (Paragraphs.Normalize(next[n].Text) != Paragraphs.Normalize(paragraphs[o].Text))
                    proposals[o] = new ParagraphProposal(patch.Id, patch.Origin, summary, "changed", next[n].Text);
            }
            var prevOld = -1;
            for (var n = 0; n < next.Count; n++)
            {
                if (map[n] >= 0) { prevOld = map[n]; continue; }
                ghosts.Add(new GhostBlock($"patch:{patch.Id}:{n}", prevOld, next[n].Heading, "proposed", next[n].Text, summary,
                    "ai", 0, null, null, null, patch.Id));
            }
        }

        // 6. paragraph state
        var result = new List<AnnotatedParagraph>();
        for (var p = 0; p < paragraphs.Count; p++)
        {
            var prop = proposals[p];
            if (prop is not null)
            {
                var who = prop.Origin switch { "improve" => "Improve with AI", "answers" => "from answers", _ => "assistant" };
                reasons[p].Insert(0, prop.Change == "removed" ? $"AI proposes to remove it (change #{prop.PatchId}, {who})" : $"AI proposes a change (#{prop.PatchId}, {who})");
            }
            var state = severity[p] == 2 ? States.Problem : prop is not null ? States.Changed : severity[p] == 1 ? States.Partial : States.Ok;
            var ordered = spans[p].OrderBy(x => x.Start).ThenByDescending(x => x.End).ToList();
            result.Add(new AnnotatedParagraph(p, paragraphs[p].Heading, paragraphs[p].Kind, paragraphs[p].Text, state, reasons[p], ordered, keys[p], prop));
        }
        ghosts = ghosts.OrderBy(g => g.AfterParagraph).ThenBy(g => g.Kind == "proposed" ? 0 : 1).ThenByDescending(g => g.Points).ToList();

        // 7. summary for the status panel
        var byOrigin = expectations.GroupBy(e => e.Origin)
            .Select(g => new OriginPoints(g.Key, OriginLabel(g.Key), g.Sum(e => e.Points),
                g.Where(e => e.State == Expectations.States.Done).Sum(e => e.Points),
                g.Where(e => e.State == Expectations.States.Partial).Sum(e => e.Points)))
            .OrderByDescending(x => x.Points).ToList();
        var done = expectations.Where(e => e.State == Expectations.States.Done).Sum(e => e.Points);
        var partial = expectations.Where(e => e.State == Expectations.States.Partial).Sum(e => e.Points);
        var counts = new ParagraphCounts(result.Count(x => x.State == States.Ok), result.Count(x => x.State == States.Partial),
            result.Count(x => x.State == States.Problem), result.Count(x => x.State == States.Changed));
        var lastChange = input.LastRevision is { } rv
            ? new LastChange(DateTime.SpecifyKind(rv.CreatedAt, DateTimeKind.Utc), rv.ActorKind, rv.Actor, rv.Origin, rv.Reason, rv.Version)
            : null;
        var summaryView = new AnnotationSummary(done, partial, expectations.Sum(e => e.Points) - done - partial, byOrigin, input.View.Gates,
            input.View.Gates.Count(g => g.Blocking && !g.Ok), counts, ghosts.Count, placeholders, unsourced, findings.Count, anchored,
            lastChange, input.Activity);
        return new AnnotationsView(s.Id, s.Version, result, ghosts, summaryView);
    }

    // ---------- requirements ----------

    private sealed record ReqState(string Id, string? Priority, bool Must, string State, string Detail, string? QuestionId, string HolderTitle);

    /// <summary>Per requirement ID its state: from this section's expectations when it holds the matrix, else from the holder's rows.</summary>
    private static Dictionary<string, ReqState> RequirementStates(Input input, List<Expectation> expectations)
    {
        var result = new Dictionary<string, ReqState>(StringComparer.Ordinal);
        var brief = input.Brief;
        if (brief is null || !ComplianceCheck.Applies(brief)) return result;
        var holder = input.Outline.FirstOrDefault(x => Expectations.OwnsMatrix(x, input.Outline));
        var isHolder = Expectations.OwnsMatrix(input.Section, input.Outline);
        var rows = !isHolder && holder is not null ? new ComplianceCheck(brief, ownsMatrix: true, confirmed: false).Rows(holder.Content) : null;
        foreach (var r in brief.Requirements)
        {
            var prio = string.IsNullOrWhiteSpace(r.Priority) || r.Priority == "unknown" ? null : r.Priority.ToUpperInvariant();
            var must = prio == "MUST";
            if (isHolder)
            {
                var e = expectations.FirstOrDefault(x => x.Key == $"req:{r.Id}");
                if (e is null) continue;
                result[r.Id] = new ReqState(r.Id, prio, must, e.State, Short(r.Text, 160), e.QuestionId, input.Section.Title);
            }
            else if (rows is not null)
            {
                var row = rows.GetValueOrDefault(r.Id);
                var state = row is null || row.Level is "tbd" or "empty" ? Expectations.States.Missing
                    : row.RowMarked ? Expectations.States.Partial : Expectations.States.Done;
                result[r.Id] = new ReqState(r.Id, prio, must, state, Short(r.Text, 160), null, holder!.Title);
            }
        }
        return result;
    }

    private static string StateWord(string state) => state switch
    {
        Expectations.States.Done => "answered",
        Expectations.States.Partial => "to confirm",
        Expectations.States.Decision => "decision",
        _ => "missing",
    };

    public static string OriginLabel(string origin) => origin switch
    {
        Expectations.Origins.Client => "Client asks",
        Expectations.Origins.Requirement => "Requirements",
        Expectations.Origins.Criterion => "Evaluation criteria",
        Expectations.Origins.Playbook => "Playbook",
        Expectations.Origins.Instruction => "Bid manager",
        Expectations.Origins.Ai => "AI decisions",
        _ => origin,
    };

    private static string FindingLabel(string kind) => kind switch
    {
        "compliance" => "AI judge · compliance",
        "missing-fact" => "AI judge · missing fact",
        "decision" => "AI judge · decision",
        _ => "AI judge · style",
    };

    // ---------- figures ----------

    /// <summary>The number token right before a figure marker ("42,000 **[TBD: verify source]**", "99.5 % [TBD…]").</summary>
    private static (int Start, string Text)? FigureBefore(string text, int markerAt)
    {
        var from = Math.Max(0, markerAt - 40);
        var window = text[from..markerAt];
        Match? best = null;
        foreach (Match m in NumRx().Matches(window)) best = m;
        if (best is null) return null;
        // only unit / % / emphasis between the figure and the marker
        var gap = window[(best.Index + best.Length)..];
        if (!Regex.IsMatch(gap, @"^\s*(?:\p{L}{1,5}\.?|%)?\s*\**\s*$")) return null;
        var end = best.Index + best.Length;
        var unit = Regex.Match(gap, @"^\s*(?:%|\p{L}{1,5}\.?)");
        if (unit.Success) end += unit.Length;
        return (from + best.Index, window[best.Index..end].TrimEnd());
    }

    // ---------- questions ----------

    /// <summary>The open question that most likely fills a placeholder: shared significant words (or the figure itself).</summary>
    private static SectionQuestion? BestQuestion(List<SectionQuestion> open, string context, string? figure)
    {
        if (open.Count == 0) return null;
        if (!string.IsNullOrWhiteSpace(figure))
        {
            var digits = Regex.Replace(figure, @"[^\d]", "");
            if (digits.Length >= 2)
                foreach (var q in open)
                    if (Regex.Replace(q.Text + " " + q.Suggestion, @"[^\d]", " ").Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(digits)) return q;
        }
        var words = Significant(context);
        if (words.Count == 0) return null;
        SectionQuestion? best = null;
        var bestScore = 0.0;
        foreach (var q in open)
        {
            var qw = Significant(q.Text);
            if (qw.Count == 0) continue;
            var common = words.Count(qw.Contains);
            if (common < 2) continue;
            var score = (double)common / Math.Min(words.Count, qw.Count);
            if (score > bestScore) { best = q; bestScore = score; }
        }
        return bestScore >= 0.3 ? best : null;
    }

    /// <summary>The sentence (or table cell) around a position.</summary>
    private static string Sentence(string text, int at)
    {
        var start = at;
        while (start > 0 && start > at - 220 && text[start - 1] is not ('.' or '\n' or '|')) start--;
        var end = at;
        while (end < text.Length && end < at + 120 && text[end] is not ('\n' or '|')) end++;
        return text[start..end];
    }

    // ---------- placing expectations ----------

    /// <summary>The paragraph whose words cover most of the expectation's significant words (≥ 60 %, at least 2 words).</summary>
    private static int? BestParagraph(List<ContentParagraph> paragraphs, string text)
    {
        var words = Significant(text);
        if (words.Count < 2) return null;
        int? best = null;
        var bestScore = 0.0;
        foreach (var p in paragraphs)
        {
            var pw = Significant(p.Heading + " " + p.Text);
            var common = words.Count(pw.Contains);
            var score = (double)common / words.Count;
            if (common >= 2 && score > bestScore) { best = p.Index; bestScore = score; }
        }
        return bestScore >= 0.6 ? best : null;
    }

    /// <summary>The last paragraph under the heading that shares most words with the expectation (≥ 2 words or half of the heading).</summary>
    private static int? HeadingParagraph(Dictionary<string, int> headingLast, string text)
    {
        var words = Significant(text);
        int? best = null;
        var bestScore = 0.0;
        foreach (var (h, last) in headingLast)
        {
            var hw = Significant(h);
            if (hw.Count == 0) continue;
            var common = words.Count(hw.Contains);
            var score = (double)common / hw.Count;
            if ((common >= 2 || score >= 0.5) && common > 0 && score > bestScore) { best = last; bestScore = score; }
        }
        return best;
    }

    private static readonly HashSet<string> Stop = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "and", "for", "with", "that", "this", "from", "into", "which", "what", "will", "shall", "must", "should", "have", "has",
        "are", "our", "your", "their", "they", "them", "been", "being", "than", "then", "also", "each", "only", "when", "where", "does",
        "state", "stated", "provide", "provided", "include", "including", "describe", "section", "proposal", "client", "confirm",
        "commit", "about", "there", "these", "those", "such", "into", "other", "more", "most", "used", "using", "same", "please",
    };

    private static HashSet<string> Significant(string? text)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in WordRx().Matches(text ?? ""))
        {
            var w = m.Value.ToLowerInvariant();
            if ((w.Length >= 4 || w.Any(char.IsDigit)) && !Stop.Contains(w)) set.Add(Stem(w));
        }
        return set;
    }

    private static string Stem(string w) => w.Length > 5 && w.EndsWith('s') ? w[..^1] : w;

    // ---------- locating a quote ----------

    /// <summary>
    /// Where a verbatim quote of the judge sits in the paragraph: exact first, then ignoring case, whitespace, markdown
    /// emphasis and table pipes. A long quote that is not found whole is located by its first 60 characters.
    /// </summary>
    public static (int Start, int End)? Locate(string text, string quote)
    {
        var q = quote.Trim().Trim('"', '“', '”', '„', '\'');
        if (q.Length < 8) return null;
        var exact = text.IndexOf(q, StringComparison.Ordinal);
        if (exact >= 0) return (exact, exact + q.Length);
        var (norm, map) = NormaliseWithMap(text);
        var nq = NormaliseWithMap(q).Norm;
        if (nq.Length < 8) return null;
        foreach (var probe in nq.Length > 60 ? new[] { nq, nq[..60] } : new[] { nq })
        {
            var at = norm.IndexOf(probe, StringComparison.OrdinalIgnoreCase);
            if (at < 0) continue;
            var start = map[at];
            var end = map[at + probe.Length - 1] + 1;
            return (start, end);
        }
        return null;
    }

    private static (string Norm, List<int> Map) NormaliseWithMap(string s)
    {
        var sb = new StringBuilder(s.Length);
        var map = new List<int>(s.Length);
        var space = true;
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (c is '*' or '_' or '`') continue;
            if (char.IsWhiteSpace(c) || c == '|')
            {
                if (space) continue;
                sb.Append(' ');
                map.Add(i);
                space = true;
                continue;
            }
            sb.Append(c is '’' or '‘' ? '\'' : c is '“' or '”' ? '"' : c is '–' or '—' ? '-' : c);
            map.Add(i);
            space = false;
        }
        while (sb.Length > 0 && sb[^1] == ' ') { sb.Length--; map.RemoveAt(map.Count - 1); }
        return (sb.ToString(), map);
    }

    private static string Short(string s, int max)
    {
        var t = SpaceRx().Replace(s, " ").Trim();
        return t.Length <= max ? t : t[..(max - 1)].TrimEnd() + "…";
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpaceRx();

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex WordRx();

    [GeneratedRegex(@"\[\s*TBD\b[^\]]*\]", RegexOptions.IgnoreCase)]
    private static partial Regex TbdRx();

    [GeneratedRegex(@"\[TBD:\s*(verify source|ověřit zdroj)\s*\]", RegexOptions.IgnoreCase)]
    private static partial Regex FigureTbdRx();

    [GeneratedRegex(@"(?<![\w.\-/])[A-Z]{1,6}-\d{1,4}(?![\w\-/]|\.\d)")]
    private static partial Regex ReqIdRx();

    [GeneratedRegex(@"^[A-Z]{1,6}-\d{1,4} ")]
    private static partial Regex ReqReasonRx();

    [GeneratedRegex(@"(?<![\p{L}\d.,])(?:\d{1,3}(?:[   ,.]\d{3})+|\d+)(?:[.,]\d+)?(?!\d)")]
    private static partial Regex NumRx();
}
