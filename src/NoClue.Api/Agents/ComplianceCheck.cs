using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using NoClue.Api.Data;

namespace NoClue.Api.Agents;

/// <summary>
/// Deterministic requirement coverage check (DR-02): compares the RFP brief's requirement IDs with the rows of the
/// compliance matrix in a section's markdown (a table with an ID column holding brief requirement IDs and a
/// compliance / status column). No LLM involved.
/// <list type="bullet">
/// <item>Missing rows are errors in the section that holds the proposal's compliance matrix (one correction round); after
/// it they are appended as <c>[TBD]</c> rows, so the gap stays visible in the proposal.</item>
/// <item>"Full" on a MUST row needs evidence (<c>complianceEvidence</c>: a KB, material or verbatim expert source; an RFP
/// quote only restates the requirement) or an expert approval of the compliance item. Otherwise it is an error, and
/// after the correction round the cell is marked "to be confirmed" — same pattern as the figure check.</item>
/// </list>
/// </summary>
public sealed partial class ComplianceCheck
{
    /// <summary>Checklist items that stand for the matrix's completeness and for its compliance statuses.</summary>
    public static readonly string[] CoverageItemKeys = ["coverage", "requirement-mapping"];
    public static readonly string[] StatusItemKeys = ["compliance-status", "requirement-mapping"];

    /// <param name="Answered">requirements with a row that states a compliance level (a [TBD] note next to it still counts)</param>
    /// <param name="FullToConfirm">MUST rows marked Full with a [TBD] marker (by the drafter or the engine)</param>
    /// <param name="FullFlagged">of those, marked by the engine because the claim had no evidence</param>
    public sealed record Summary(int Total, int Answered, int MustTotal, int MustAnswered, int RowsAdded, int FullToConfirm, int FullFlagged, bool OwnsMatrix)
    {
        /// <summary>What the check found in the drafter's first submit (before the correction round), if anything.</summary>
        public string? FirstSubmit { get; init; }
        public string Short => $"{Answered}/{Total} requirements answered";
        public string Describe()
        {
            var parts = new List<string>
            {
                OwnsMatrix ? $"requirement coverage {Answered}/{Total} answered ({MustAnswered}/{MustTotal} MUST)"
                           : $"compliance table answers {Answered} of {Total} requirements (the full matrix is in another part)",
            };
            if (RowsAdded > 0) parts.Add($"{RowsAdded} without a row added as [TBD]");
            if (FirstSubmit is not null) parts.Add($"first submit sent back: {FirstSubmit}");
            if (FullToConfirm > 0) parts.Add($"{FullToConfirm} \"Full\" on MUST rows to be confirmed" + (FullFlagged > 0 ? $" ({FullFlagged} marked by the engine: no source)" : ""));
            return string.Join(" · ", parts);
        }
    }

    private sealed record MatrixRow(int Line, string[] Cells, int StatusCol, List<string> ReqIds, List<string> IssueIds)
    {
        public string Status => StatusCol < Cells.Length ? Cells[StatusCol] : "";
    }

    private sealed record Matrix(int HeaderLine, int LastLine, string[] Header, int IdCol, int StatusCol, List<MatrixRow> Rows);

    private readonly RfpBrief _brief;
    private readonly bool _ownsMatrix;
    private readonly bool _confirmed;
    private readonly Dictionary<string, Regex> _idRx = new(StringComparer.Ordinal);

    public List<string> Errors { get; } = [];
    /// <summary>Requirement IDs without a matrix row (filled by <see cref="Check"/>).</summary>
    public List<string> MissingIds { get; } = [];
    /// <summary>MUST rows marked "Full" without evidence or confirmation.</summary>
    public List<string> UnconfirmedFull { get; } = [];
    public bool HasMatrix { get; private set; }

    /// <summary>Short account of the findings, e.g. "2 rows missing, 12 Full on MUST without evidence"; null when clean.</summary>
    public string? Findings()
    {
        var parts = new List<string>();
        if (MissingIds.Count > 0) parts.Add(HasMatrix ? $"{MissingIds.Count} rows missing" : "no matrix");
        if (UnconfirmedFull.Count > 0) parts.Add($"{UnconfirmedFull.Count} Full on MUST without evidence");
        if (IssueRowCount > 0) parts.Add($"{IssueRowCount} rows for issues");
        return parts.Count == 0 ? null : string.Join(", ", parts);
    }

    private int IssueRowCount { get; set; }

    /// <param name="ownsMatrix">This section holds the proposal's compliance matrix: every requirement needs a row.</param>
    /// <param name="confirmed">The expert approved the compliance statuses (re-draft): "Full" needs no further evidence.</param>
    public ComplianceCheck(RfpBrief brief, bool ownsMatrix, bool confirmed)
    {
        _brief = brief;
        _ownsMatrix = ownsMatrix;
        _confirmed = confirmed;
        foreach (var id in brief.Requirements.Select(r => r.Id).Concat(brief.Issues.Select(i => i.Id)).Distinct())
            _idRx[id] = new Regex($@"(?<![\w.\-/]){Regex.Escape(id)}(?![\w\-/]|\.\d)", RegexOptions.CultureInvariant);
    }

    /// <summary>Whether the check runs at all for a section: a brief with requirements and a matrix owner or a matrix in the text.</summary>
    public static bool Applies(RfpBrief? brief) => brief is not null && brief.Requirements.Count > 0;

    /// <summary>Checks the content; <paramref name="checkSource"/> validates evidence sources (verbatim quotes, existing refs).</summary>
    public void Check(string content, JsonElement args, Func<JsonElement, (SourceRef? Source, string? Error)> checkSource)
    {
        var matrices = Parse(content);
        HasMatrix = matrices.Count > 0;
        if (!HasMatrix && !_ownsMatrix) return;
        if (!HasMatrix)
        {
            Errors.Add($"no compliance matrix found: this part must contain a table with an ID column and a compliance column, one row for every requirement of the RFP brief ({_brief.Requirements.Count})");
            MissingIds.AddRange(_brief.Requirements.Select(r => r.Id));
            return;
        }

        var rows = matrices.SelectMany(m => m.Rows).ToList();
        var covered = rows.SelectMany(r => r.ReqIds).ToHashSet();
        if (_ownsMatrix)
        {
            MissingIds.AddRange(_brief.Requirements.Where(r => !covered.Contains(r.Id)).Select(r => r.Id));
            if (MissingIds.Count > 0)
                Errors.Add($"compliance matrix: {MissingIds.Count} of {_brief.Requirements.Count} requirements of the RFP brief have no row: {List(MissingIds)}. " +
                           "Add one row per requirement ID (the client's IDs and order) with the compliance level, or **[TBD: ...]** and a question");
        }
        var issueRows = rows.Where(r => r.ReqIds.Count == 0 && r.IssueIds.Count > 0).SelectMany(r => r.IssueIds).Distinct().ToList();
        IssueRowCount = issueRows.Count;
        if (issueRows.Count > 0)
            Errors.Add($"compliance matrix: {List(issueRows)} are the client's issues / risks, not requirements; leave them out of the matrix " +
                       "(refer to them where a requirement answers them)");

        if (_confirmed) return;
        var evidence = Evidence(args, checkSource);
        var must = _brief.Requirements.Where(r => r.Priority == "MUST").Select(r => r.Id).ToHashSet();
        foreach (var r in rows.Where(r => StatusOf(r.Status) == "full" && !TbdRx().IsMatch(r.Status)))   // a [TBD] marker = already open
            foreach (var id in r.ReqIds.Where(must.Contains))
                if (!evidence.Contains(id) && !UnconfirmedFull.Contains(id)) UnconfirmedFull.Add(id);
        if (UnconfirmedFull.Count > 0)
            Errors.Add($"\"Full\" on MUST rows without a source or expert confirmation: {List(UnconfirmedFull)}. For each, add complianceEvidence " +
                       "{id, sources} with a kb_document / kb_project / material source or an expert answer quoted verbatim (an RFP quote only " +
                       "restates the requirement), or keep Full and add **[TBD: confirm]** in the cell and ask the architect. Do not downgrade a requirement " +
                       "to Partial only because the evidence is missing: Partial means something is really missing in our solution");
    }

    /// <summary>
    /// After the correction round: marks unconfirmed "Full" cells and appends rows for missing requirements, so the
    /// matrix is complete and every gap is visible. Returns the new content and the summary.
    /// </summary>
    public (string Content, Summary Summary) Apply(string content, string language)
    {
        var lines = content.Split('\n').ToList();
        var matrices = Parse(content);
        var confirm = language switch { "Czech" => "**[TBD: potvrdit]**", "German" => "**[TBD: bestätigen]**", _ => "**[TBD: confirm]**" };
        var answer = language switch { "Czech" => "**[TBD: odpovědět]**", "German" => "**[TBD: beantworten]**", _ => "**[TBD: answer]**" };

        // 1. "Full" on MUST rows without evidence → to be confirmed
        foreach (var r in matrices.SelectMany(m => m.Rows).Where(r => r.ReqIds.Any(UnconfirmedFull.Contains) && StatusOf(r.Status) == "full" && !TbdRx().IsMatch(r.Status)))
        {
            var cells = r.Cells.ToArray();
            cells[r.StatusCol] = $"{cells[r.StatusCol]} {confirm}";
            lines[r.Line] = Row(cells);
        }

        // 2. requirements without a row → [TBD] rows at the end of the main matrix (or a new table)
        var added = 0;
        if (_ownsMatrix && MissingIds.Count > 0)
        {
            var missing = _brief.Requirements.Where(r => MissingIds.Contains(r.Id)).ToList();
            var main = matrices.OrderByDescending(m => m.Rows.Sum(r => r.ReqIds.Count)).FirstOrDefault();
            if (main is not null)
            {
                var textCol = FindCol(main.Header, RequirementHeaderRx(), main.IdCol, main.StatusCol)
                              ?? (main.IdCol + 1 < main.Header.Length && main.IdCol + 1 != main.StatusCol ? main.IdCol + 1 : null);
                var prioCol = FindCol(main.Header, PriorityHeaderRx(), main.IdCol, main.StatusCol);
                var newRows = missing.Select(req =>
                {
                    var cells = Enumerable.Repeat("", main.Header.Length).ToArray();
                    cells[main.IdCol] = req.Id;
                    if (textCol is { } t) cells[t] = Esc(req.Text);
                    if (prioCol is { } p) cells[p] = req.Priority;
                    cells[main.StatusCol] = answer;
                    return Row(cells);
                }).ToList();
                lines.InsertRange(main.LastLine + 1, newRows);
            }
            else
            {
                var (h, title) = language switch
                {
                    "Czech" => ("| ID | Požadavek | Priorita | Splnění |", "### Požadavky bez odpovědi"),
                    "German" => ("| ID | Anforderung | Priorität | Erfüllung |", "### Noch nicht beantwortete Anforderungen"),
                    _ => ("| ID | Requirement | Priority | Compliance |", "### Requirements not yet answered"),
                };
                lines.AddRange(["", title, "", h, "|---|---|---|---|"]);
                lines.AddRange(missing.Select(req => Row([req.Id, Esc(req.Text), req.Priority, answer])));
            }
            added = missing.Count;
        }
        var result = string.Join("\n", lines);
        return (result, Summarize(result, added));
    }

    /// <summary>Coverage of the (final) content: a requirement is answered when a row has a compliance level that is not [TBD].</summary>
    public Summary Summarize(string content, int rowsAdded = 0)
    {
        var rows = Parse(content).SelectMany(m => m.Rows).ToList();
        var answered = rows.Where(r => StatusOf(r.Status) is not ("tbd" or "empty")).SelectMany(r => r.ReqIds).ToHashSet();
        var must = _brief.Requirements.Where(r => r.Priority == "MUST").ToList();
        var mustIds = must.Select(r => r.Id).ToHashSet();
        var toConfirm = rows.Where(r => StatusOf(r.Status) == "full" && TbdRx().IsMatch(r.Status)).SelectMany(r => r.ReqIds).Where(mustIds.Contains).Distinct().Count();
        return new Summary(_brief.Requirements.Count, _brief.Requirements.Count(r => answered.Contains(r.Id)),
            must.Count, must.Count(r => answered.Contains(r.Id)), rowsAdded, toConfirm, UnconfirmedFull.Count, _ownsMatrix);
    }

    /// <summary>One requirement's row in the matrix (workspace expectations, W2): the level as <see cref="StatusOf"/> reads it
    /// and whether the cell carries a [TBD] marker ("Full [TBD: confirm]" = answered, claim open); <c>RowMarked</c>: a [TBD]
    /// marker in any cell of the row (e.g. "Fully met" with "[TBD: provide the certificate]" in the how-we-meet-it column).</summary>
    public sealed record RequirementRow(string Id, string Level, bool Marked, bool RowMarked, string Cell);

    /// <summary>Per requirement ID the first matrix row that holds it; requirements without a row are absent.</summary>
    public Dictionary<string, RequirementRow> Rows(string content)
    {
        var result = new Dictionary<string, RequirementRow>(StringComparer.Ordinal);
        foreach (var r in Parse(content).SelectMany(m => m.Rows))
            foreach (var id in r.ReqIds)
                result.TryAdd(id, new RequirementRow(id, StatusOf(r.Status), TbdRx().IsMatch(r.Status), r.Cells.Any(c => TbdRx().IsMatch(c)), r.Status));
        return result;
    }

    /// <summary>Downgrades the coverage / status checklist items the summary contradicts and adds the engine's count to the note.</summary>
    public void AdjustItems(List<SectionItem> items, Summary sum)
    {
        if (sum.OwnsMatrix && items.FirstOrDefault(i => CoverageItemKeys.Contains(i.Key)) is { } cov)
        {
            var note = $"{sum.Short} ({sum.MustAnswered}/{sum.MustTotal} MUST)";
            if (sum.RowsAdded > 0)
            {
                note += $"; {sum.RowsAdded} without a row, added as [TBD]";
                if (cov.State == ItemState.Sourced) cov.State = ItemState.Drafted;
            }
            cov.Note = string.IsNullOrWhiteSpace(cov.Note) ? note : $"{note} · {cov.Note}";
        }
        if (sum.FullFlagged > 0 && items.FirstOrDefault(i => StatusItemKeys.Contains(i.Key)) is { } st)
        {
            var add = $"{sum.FullFlagged} \"Full\" on MUST rows without a source, to be confirmed";
            if (st.State == ItemState.Sourced) st.State = ItemState.Drafted;
            if (st.Note?.Contains(add) != true) st.Note = string.IsNullOrWhiteSpace(st.Note) ? add : $"{st.Note} ({add})";
        }
    }

    // ---------- parsing ----------

    private List<Matrix> Parse(string content)
    {
        var lines = content.Split('\n');
        var result = new List<Matrix>();
        var reqIds = _brief.Requirements.Select(r => r.Id).ToList();
        var issueIds = _brief.Issues.Select(i => i.Id).ToList();
        for (var i = 0; i < lines.Length; i++)
        {
            if (!IsTableLine(lines[i]) || i + 1 >= lines.Length || !SeparatorRx().IsMatch(lines[i + 1].Trim())) continue;
            var headerLine = i;
            var header = Cells(lines[i]);
            var body = new List<(int Line, string[] Cells)>();
            var j = i + 2;
            for (; j < lines.Length && IsTableLine(lines[j]); j++) body.Add((j, Cells(lines[j])));
            var last = j - 1;
            i = last;

            var statusCol = FindCol(header, StatusHeaderRx(), -1, -1);
            if (statusCol is null || body.Count == 0) continue;
            // the ID column: the one whose cells hold the most brief IDs
            var idCol = Enumerable.Range(0, header.Length).Where(c => c != statusCol)
                .Select(c => (c, hits: body.Count(r => c < r.Cells.Length && IdsIn(r.Cells[c], reqIds).Count + IdsIn(r.Cells[c], issueIds).Count > 0)))
                .OrderByDescending(x => x.hits).ThenBy(x => x.c).First();
            if (idCol.hits == 0) continue;
            var rows = body.Select(r =>
            {
                var idCell = idCol.c < r.Cells.Length ? r.Cells[idCol.c] : "";
                var cells = r.Cells.Length >= header.Length ? r.Cells : [.. r.Cells, .. Enumerable.Repeat("", header.Length - r.Cells.Length)];
                return new MatrixRow(r.Line, cells, statusCol.Value, IdsIn(idCell, reqIds), IdsIn(idCell, issueIds));
            }).ToList();
            if (rows.All(r => r.ReqIds.Count == 0)) continue;   // a table of issues or risks, not a compliance matrix
            result.Add(new Matrix(headerLine, last, header, idCol.c, statusCol.Value, rows));
        }
        return result;
    }

    private List<string> IdsIn(string cell, List<string> ids)
    {
        var clean = cell.Replace("*", "").Replace("`", "");
        return ids.Where(id => clean.Contains(id, StringComparison.Ordinal) && _idRx[id].IsMatch(clean)).ToList();
    }

    private static HashSet<string> Evidence(JsonElement args, Func<JsonElement, (SourceRef? Source, string? Error)> checkSource)
    {
        var ok = new HashSet<string>(StringComparer.Ordinal);
        if (!args.TryGetProperty("complianceEvidence", out var arr) || arr.ValueKind != JsonValueKind.Array) return ok;
        foreach (var e in arr.EnumerateArray())
        {
            var id = AgentLoop.Str(e, "id").Trim();
            if (id.Length == 0 || !e.TryGetProperty("sources", out var srcs) || srcs.ValueKind != JsonValueKind.Array) continue;
            foreach (var s in srcs.EnumerateArray())
                if (checkSource(s) is { Source: { Kind: not "rfp" } }) { ok.Add(id); break; }
        }
        return ok;
    }

    /// <summary>
    /// tbd / empty / not / partial / alternative / full / other — negatives and partials are tested first. A [TBD] marker
    /// next to a stated level ("Full [TBD: confirm]") keeps the level: the requirement is answered, the claim is open.
    /// </summary>
    public static string StatusOf(string cell)
    {
        var c = cell.Replace("*", "").Trim();
        if (c.Length == 0) return "empty";
        c = TbdRx().Replace(c, "").Trim();
        if (c.Length == 0 || c.Equals("TBD", StringComparison.OrdinalIgnoreCase)) return "tbd";
        if (NotRx().IsMatch(c)) return "not";
        if (PartialRx().IsMatch(c)) return "partial";
        if (c.Contains("alternativ", StringComparison.OrdinalIgnoreCase)) return "alternative";
        if (FullRx().IsMatch(c)) return "full";
        return "other";
    }

    private static int? FindCol(string[] header, Regex rx, int skip1, int skip2)
    {
        for (var c = 0; c < header.Length; c++)
            if (c != skip1 && c != skip2 && rx.IsMatch(header[c])) return c;
        return null;
    }

    private static bool IsTableLine(string line) => line.TrimStart().StartsWith('|');

    private static string[] Cells(string line)
    {
        var t = line.Trim();
        if (t.StartsWith('|')) t = t[1..];
        if (t.EndsWith('|') && !t.EndsWith("\\|")) t = t[..^1];
        return EscPipeRx().Split(t).Select(c => c.Trim()).ToArray();
    }

    private static string Row(IEnumerable<string> cells) => "| " + string.Join(" | ", cells) + " |";
    private static string Esc(string s) => s.Replace("|", "/").Replace("\n", " ");
    private static string List(List<string> ids) => string.Join(", ", ids.Take(40)) + (ids.Count > 40 ? $" (+{ids.Count - 40} more)" : "");

    [GeneratedRegex(@"^\|?\s*:?-{2,}:?\s*(\|\s*:?-{2,}:?\s*)*\|?$")]
    private static partial Regex SeparatorRx();

    [GeneratedRegex(@"\[TBD[^\]]*\]", RegexOptions.IgnoreCase)]
    private static partial Regex TbdRx();

    [GeneratedRegex(@"(?<!\\)\|")]
    private static partial Regex EscPipeRx();

    [GeneratedRegex(@"(?i)(compliance|complies|status|fulfil|erfüll|konformit|plnění|splnění|soulad|zgodno|spełn)")]
    private static partial Regex StatusHeaderRx();

    [GeneratedRegex(@"(?i)(requirement|anforderung|požadav|wymagani|beschreibung|description|title|titel|název|text)")]
    private static partial Regex RequirementHeaderRx();

    [GeneratedRegex(@"(?i)(priorit|moscow|muss|kategorie)")]
    private static partial Regex PriorityHeaderRx();

    [GeneratedRegex(@"(?i)(\bnot\b|\bno\b|non-?compliant|\bnicht\b|\bnein\b|\bkein|nesplň|nesplněn|\bne\b|\bnie\b|niespełn|nicht erfüllt)")]
    private static partial Regex NotRx();

    [GeneratedRegex(@"(?i)(partial|partly|teilweise|teilw\.|částečn|czȩściow|częściow)")]
    private static partial Regex PartialRx();

    [GeneratedRegex(@"(?i)(\bfull|\bfully|\byes\b|\bcompliant\b|\bmet\b|erfüllt|vollständig|\bvoll\b|\bja\b|splněn|splňuje|plně|\bano\b|spełni|\btak\b|✓|✔)")]
    private static partial Regex FullRx();
}
