using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NoClue.Api.Agents;

/// <summary>
/// Deterministic check of the figures in a section's text: every number, date and requirement ID must appear in a source
/// (RFP, materials, knowledge base, expert answers, sections it builds on) or be declared as a calculation over source
/// numbers. Figures already marked "[TBD ...]" are skipped. No LLM involved.
/// </summary>
public sealed partial class FactCheck
{
    public sealed record Finding(string Kind, string Text, int Index, int Length);

    private readonly HashSet<string> _numbers = new(StringComparer.Ordinal);
    private readonly HashSet<string> _dates = new(StringComparer.Ordinal);
    private readonly string _idCorpus;
    private readonly List<string> _derived = [];

    public List<string> Errors { get; } = [];

    public FactCheck(IEnumerable<string> corpus, IEnumerable<DateOnly> knownDates)
    {
        var ids = new StringBuilder();
        foreach (var text in corpus)
        {
            if (string.IsNullOrEmpty(text)) continue;
            ids.Append(text).Append('\n');
            var masked = MaskDates(text, d => { _dates.Add(d); if (d.Length == 10) _dates.Add(d[..7]); });
            masked = IdRx().Replace(masked, m => new string(' ', m.Length));
            foreach (var (_, cands, _, _) in Numbers(masked)) _numbers.UnionWith(cands);
        }
        foreach (var d in knownDates) { _dates.Add(d.ToString("yyyy-MM-dd")); _dates.Add(d.ToString("yyyy-MM")); }
        _idCorpus = ids.ToString();
    }

    /// <summary>Accepts declared calculations (value = expression over source numbers); invalid ones become errors.</summary>
    public void AddDerived(JsonElement args)
    {
        if (!args.TryGetProperty("derivedFigures", out var arr) || arr.ValueKind != JsonValueKind.Array) return;
        foreach (var d in arr.EnumerateArray())
        {
            var value = AgentLoop.Str(d, "value");
            var expr = AgentLoop.Str(d, "expression");
            var vals = Candidates(value.Trim());
            if (vals.Count == 0) { Errors.Add($"derivedFigures: value '{value}' is not a number"); continue; }
            if (!TryEval(expr, out var result, out var operands, out var err)) { Errors.Add($"derivedFigures: '{expr}' is not arithmetic over plain numbers ({err})"); continue; }
            var unknown = operands.Where(o => !_numbers.Contains(o)).ToList();
            if (unknown.Count > 0) { Errors.Add($"derivedFigures: operands {string.Join(", ", unknown)} of '{expr}' are not in any source"); continue; }
            if (!vals.Any(v => Close(decimal.Parse(v, CultureInfo.InvariantCulture), result)))
            { Errors.Add($"derivedFigures: '{expr}' = {Fmt(result)}, not {value}"); continue; }
            _derived.AddRange(vals);
        }
    }

    /// <summary>Figures in the content that no source backs.</summary>
    public List<Finding> Check(string content)
    {
        var findings = new List<Finding>();
        if (string.IsNullOrWhiteSpace(content)) return findings;
        var text = TbdRx().Replace(content, m => new string(' ', m.Length));   // the model already flagged these

        foreach (Match m in IdRx().Matches(text))
            if (!_idCorpus.Contains(m.Value, StringComparison.Ordinal) && !Flagged(content, m.Index + m.Length))
                findings.Add(new Finding("requirement ID", m.Value, m.Index, m.Length));
        text = IdRx().Replace(text, m => new string(' ', m.Length));

        var dateFindings = new List<Finding>();
        text = MaskDates(text, null, (iso, idx, len) =>
        {
            if (!_dates.Contains(iso) && !Flagged(content, idx + len)) dateFindings.Add(new Finding("date", content.Substring(idx, len), idx, len));
        });
        findings.AddRange(dateFindings);

        foreach (var (raw, cands, idx, len) in Numbers(text))
        {
            if (cands.All(c => decimal.Parse(c, CultureInfo.InvariantCulture) is var v && v < 10 && v == Math.Floor(v))) continue;   // small counts, list numbers
            if (cands.Any(c => _numbers.Contains(c) || _derived.Contains(c))) continue;
            if (Flagged(content, idx + len)) continue;
            findings.Add(new Finding("number", raw, idx, len));
        }
        return findings.OrderBy(f => f.Index).ToList();
    }

    /// <summary>Appends a visible marker after every unverified figure so the expert sees it.</summary>
    public static string Flag(string content, List<Finding> findings, string language)
    {
        var marker = language == "Czech" ? " **[TBD: ověřit zdroj]**" : " **[TBD: verify source]**";
        var sb = new StringBuilder(content);
        foreach (var f in findings.OrderByDescending(f => f.Index)) sb.Insert(f.Index + f.Length, marker);
        return sb.ToString();
    }

    public static string Describe(List<Finding> findings)
        => string.Join(", ", findings.Take(15).Select(f => $"{f.Kind} \"{f.Text}\"")) + (findings.Count > 15 ? $" (+{findings.Count - 15} more)" : "");

    // ---------- figures ----------

    [GeneratedRegex(@"\b[A-Z]{1,6}-\d{1,4}\b")]
    private static partial Regex IdRx();

    [GeneratedRegex(@"\[TBD[^\]]*\]")]
    private static partial Regex TbdRx();

    // grouped thousands (space, nbsp, thin space, comma or dot) or a plain number, optional decimals, optional scale word
    [GeneratedRegex(@"(?<![\p{L}\d.,])(\d{1,3}(?:[   ]\d{3})+(?:[.,]\d+)?|\d{1,3}(?:,\d{3})+(?:\.\d+)?|\d{1,3}(?:\.\d{3})+(?:,\d+)?|\d+(?:[.,]\d+)?)(?!\d)(?:\s?(mld\.?|miliard\w*|bn|billion\w*|mil\.?|milion\w*|million\w*|Mio\.?|M|tis\.?|thousand\w*|k)(?![\p{L}]))?")]
    private static partial Regex NumRx();

    private static IEnumerable<(string Raw, HashSet<string> Candidates, int Index, int Length)> Numbers(string text)
    {
        foreach (Match m in NumRx().Matches(text))
        {
            var cands = Candidates(m.Groups[1].Value);
            if (cands.Count == 0) continue;
            if (m.Groups[2].Success && Scale(m.Groups[2].Value) is { } f)
                foreach (var c in cands.ToList()) cands.Add(Fmt(decimal.Parse(c, CultureInfo.InvariantCulture) * f));
            yield return (m.Value, cands, m.Index, m.Length);
        }
    }

    private static decimal? Scale(string w)
    {
        w = w.ToLowerInvariant().TrimEnd('.');
        if (w.StartsWith("mld") || w.StartsWith("miliard") || w.StartsWith("bn") || w.StartsWith("billion")) return 1_000_000_000m;
        if (w.StartsWith("mil") || w == "m" || w.StartsWith("mio")) return 1_000_000m;
        if (w.StartsWith("tis") || w.StartsWith("thousand") || w == "k") return 1_000m;
        return null;
    }

    /// <summary>All plausible values of a number token ("1,350" may be 1350 or 1.35).</summary>
    private static HashSet<string> Candidates(string token)
    {
        var res = new HashSet<string>(StringComparer.Ordinal);
        var t = token.Replace(" ", "").Replace(" ", "").Replace(" ", "");
        void Add(string s) { if (decimal.TryParse(s, NumberStyles.Number & ~NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var v)) res.Add(Fmt(v)); }
        var commas = t.Count(c => c == ',');
        var dots = t.Count(c => c == '.');
        if (commas > 0 && dots > 0)
        {
            var dec = t.LastIndexOf(',') > t.LastIndexOf('.') ? ',' : '.';
            var grp = dec == ',' ? '.' : ',';
            Add(t.Replace(grp.ToString(), "").Replace(dec, '.'));
        }
        else if (commas + dots == 0) Add(t);
        else
        {
            var sep = commas > 0 ? ',' : '.';
            var parts = t.Split(sep);
            if (parts.Length > 2) Add(t.Replace(sep.ToString(), ""));
            else
            {
                Add(parts[0] + "." + parts[1]);                       // decimal
                if (parts[1].Length == 3) Add(parts[0] + parts[1]);   // or thousands
            }
        }
        return res;
    }

    private static string Fmt(decimal v) => v.ToString("0.############", CultureInfo.InvariantCulture);

    private static bool Close(decimal a, decimal b) => a == b || (b != 0 && Math.Abs((a - b) / b) <= 0.005m);

    private static bool Flagged(string content, int end)
        => end < content.Length && Regex.IsMatch(content[end..Math.Min(content.Length, end + 24)], @"^\s*(?:\p{L}{1,5}\.?|%)?\s*\**\s*\[TBD");

    // ---------- dates ----------

    private static readonly Dictionary<string, int> Months = BuildMonths();

    private static Dictionary<string, int> BuildMonths()
    {
        var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        string[][] names =
        [
            ["january", "jan", "leden", "ledna", "januar", "januari", "stycznia", "styczeń"],
            ["february", "feb", "únor", "února", "februar", "lutego", "luty"],
            ["march", "mar", "březen", "března", "märz", "marca", "marzec"],
            ["april", "apr", "duben", "dubna", "kwietnia", "kwiecień"],
            ["may", "květen", "května", "mai", "maja", "maj"],
            ["june", "jun", "červen", "června", "juni", "czerwca", "czerwiec"],
            ["july", "jul", "červenec", "července", "juli", "lipca", "lipiec"],
            ["august", "aug", "srpen", "srpna", "sierpnia", "sierpień"],
            ["september", "sep", "sept", "září", "września", "wrzesień"],
            ["october", "oct", "říjen", "října", "oktober", "października", "październik"],
            ["november", "nov", "listopad", "listopadu", "listopada"],
            ["december", "dec", "prosinec", "prosince", "dezember", "grudnia", "grudzień"],
        ];
        for (var i = 0; i < names.Length; i++) foreach (var n in names[i]) d[n] = i + 1;
        return d;
    }

    [GeneratedRegex(@"\b(\d{4})-(\d{2})-(\d{2})\b|\b(\d{1,2})\.\s?(\d{1,2})\.\s?(\d{4})\b|\b(\d{1,2})\.?\s+(\p{L}{3,12})\.?\s+(\d{4})\b|\b(\p{L}{3,12})\.?\s+(\d{1,2}),?\s+(\d{4})\b|\b(\p{L}{3,12})\s+(\d{4})\b")]
    private static partial Regex DateRx();

    /// <summary>Replaces dates with spaces; reports each as ISO (yyyy-MM-dd, or yyyy-MM for "June 2027").</summary>
    private static string MaskDates(string text, Action<string>? onCorpus, Action<string, int, int>? onContent = null)
    {
        return DateRx().Replace(text, m =>
        {
            string? iso = null;
            var g = m.Groups;
            if (g[1].Success) iso = Iso(g[1].Value, g[2].Value, g[3].Value);
            else if (g[4].Success) iso = Iso(g[6].Value, g[5].Value, g[4].Value);
            else if (g[7].Success && Months.TryGetValue(g[8].Value, out var m1)) iso = Iso(g[9].Value, m1.ToString(), g[7].Value);
            else if (g[10].Success && Months.TryGetValue(g[10].Value, out var m2)) iso = Iso(g[12].Value, m2.ToString(), g[11].Value);
            else if (g[13].Success && Months.TryGetValue(g[13].Value, out var m3) && int.Parse(g[14].Value) is >= 1990 and <= 2100) iso = $"{g[14].Value}-{m3:00}";
            if (iso is null) return m.Value;
            onCorpus?.Invoke(iso);
            onContent?.Invoke(iso, m.Index, m.Length);
            return new string(' ', m.Length);
        });
    }

    private static string? Iso(string y, string mo, string d)
        => int.TryParse(y, out var yy) && int.TryParse(mo, out var mm) && int.TryParse(d, out var dd) && mm is >= 1 and <= 12 && dd is >= 1 and <= 31 && yy is >= 1990 and <= 2100
            ? $"{yy:0000}-{mm:00}-{dd:00}" : null;

    // ---------- arithmetic ----------

    /// <summary>+ - * / and parentheses over plain numbers (no thousands separators).</summary>
    private static bool TryEval(string expr, out decimal result, out List<string> operands, out string error)
    {
        var ops = new List<string>();
        operands = ops;
        result = 0;
        error = "";
        var s = expr.Replace(" ", "").Replace(" ", "").Replace(",", "").Replace("×", "*").Replace("·", "*");
        var pos = 0;
        try
        {
            result = Sum();
            if (pos != s.Length) { error = $"unexpected '{s[pos]}'"; return false; }
            return ops.Count >= 1;
        }
        catch (Exception ex) when (ex is FormatException or DivideByZeroException or OverflowException) { error = ex.Message; return false; }

        decimal Sum()
        {
            var v = Product();
            while (pos < s.Length && s[pos] is '+' or '-') { var op = s[pos++]; var r = Product(); v = op == '+' ? v + r : v - r; }
            return v;
        }
        decimal Product()
        {
            var v = Atom();
            while (pos < s.Length && s[pos] is '*' or '/') { var op = s[pos++]; var r = Atom(); v = op == '*' ? v * r : v / r; }
            return v;
        }
        decimal Atom()
        {
            if (pos < s.Length && s[pos] == '(') { pos++; var v = Sum(); if (pos >= s.Length || s[pos] != ')') throw new FormatException("missing )"); pos++; return v; }
            var start = pos;
            while (pos < s.Length && (char.IsDigit(s[pos]) || s[pos] == '.')) pos++;
            if (pos == start) throw new FormatException("number expected");
            var tok = s[start..pos];
            var v2 = decimal.Parse(tok, CultureInfo.InvariantCulture);
            ops.Add(Fmt(v2));
            return v2;
        }
    }
}
