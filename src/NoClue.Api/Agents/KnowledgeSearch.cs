using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using NoClue.Api.Data;

namespace NoClue.Api.Agents;

/// <summary>Everything the tools may read for one project, loaded once per unit of work.</summary>
public sealed class KnowledgeContext
{
    public required Project Project { get; init; }
    public required List<Expert> Experts { get; init; }
    /// <summary>Knowledge-base documents that may be searched and cited (winning-section examples are not among them).</summary>
    public required List<KbDocument> Documents { get; init; }
    /// <summary>Winning sections (DR-05): a pattern for structure and tone only, never searched, cited or counted as a fact source.</summary>
    public List<KbDocument> WinningSections { get; init; } = [];
    public required List<KbProject> KbProjects { get; init; }
    public required List<ProjectFile> RfpFiles { get; init; }
    public required List<ProjectFile> Materials { get; init; }   // all materials of the project

    public static async Task<KnowledgeContext> LoadAsync(NoClueDb db, int projectId, CancellationToken ct)
    {
        var project = await db.Projects.AsNoTracking().FirstAsync(p => p.Id == projectId, ct);
        var files = await db.ProjectFiles.AsNoTracking().Where(f => f.ProjectId == projectId).OrderBy(f => f.Id).ToListAsync(ct);
        var docs = await db.KbDocuments.AsNoTracking().ToListAsync(ct);
        return new KnowledgeContext
        {
            Project = project,
            Experts = await db.Experts.AsNoTracking().ToListAsync(ct),
            Documents = docs.Where(d => d.Type != KbDocument.WinningSection).ToList(),
            WinningSections = docs.Where(d => d.Type == KbDocument.WinningSection).ToList(),
            KbProjects = await db.KbProjects.AsNoTracking().ToListAsync(ct),
            RfpFiles = files.Where(f => f.Kind == "rfp").ToList(),
            Materials = files.Where(f => f.Kind == "material").ToList(),
        };
    }
}

/// <summary>Simple keyword scoring over the knowledge base and project files. No embeddings.</summary>
public static class KnowledgeSearch
{
    private static readonly HashSet<string> Stop = new(StringComparer.Ordinal)
    {
        "the","and","for","with","our","are","was","that","this","from","what","which","how","all","any","you","your","not","have",
        "a","an","of","to","in","on","by","or","is","be","as","at","it","we",
        "a","i","v","ve","na","se","je","jsou","pro","ze","do","od","po","k","s","z","o","u","to","ktery","ktera","ktere","jak","nebo","jako",
    };

    public static string Fold(string s)
    {
        var d = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length);
        foreach (var c in d)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }

    private static readonly Regex WordRx = new(@"[\p{L}\p{N}]+", RegexOptions.Compiled);

    public static List<string> Tokens(string s) => WordRx.Matches(Fold(s)).Select(m => m.Value).ToList();

    /// <summary>Query terms reduced to a short stem so that simple inflections (Czech, English plural) still match.</summary>
    public static List<string> Terms(string query)
        => Tokens(query).Where(t => t.Length >= 2 && !Stop.Contains(t)).Select(t => t.Length > 6 ? t[..6] : t).Distinct().ToList();

    public static double Score(IReadOnlyList<string> terms, string text)
    {
        if (terms.Count == 0 || string.IsNullOrEmpty(text)) return 0;
        var toks = Tokens(text);
        double score = 0;
        var matched = 0;
        foreach (var t in terms)
        {
            var n = toks.Count(x => x.StartsWith(t, StringComparison.Ordinal));
            if (n > 0) { matched++; score += 1 + Math.Log(n); }
        }
        // reward covering several terms
        return matched == 0 ? 0 : score * (0.5 + 0.5 * matched / terms.Count);
    }

    public sealed record Hit(string Ref, string Kind, double Score, string Text);

    public static List<Hit> Search(KnowledgeContext ctx, string query, IReadOnlyCollection<string>? boostTags = null, int max = 6, int? sectionIdForMaterials = null)
    {
        var terms = Terms(query);
        var hits = new List<Hit>();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        boostTags ??= [];

        foreach (var d in ctx.Documents)
        {
            var s = Score(terms, d.Title) * 3 + Score(terms, string.Join(' ', d.Tags) + " " + d.Type) * 2 + Score(terms, d.Content);
            if (s <= 0) continue;
            if (boostTags.Any(t => d.Tags.Contains(t, StringComparer.OrdinalIgnoreCase) || d.Type.Equals(t, StringComparison.OrdinalIgnoreCase))) s *= 1.3;
            var flags = new List<string>();
            if (!d.Approved) flags.Add("NOT APPROVED");
            if (d.ValidUntil is { } v) flags.Add(v < today ? $"EXPIRED {v:yyyy-MM-dd}" : $"valid until {v:yyyy-MM-dd}");
            // entries approved from an uploaded source say whom they are about, as of when, and where they come from
            var about = new List<string>();
            if (!string.IsNullOrEmpty(d.Scope)) about.Add($"applies to {d.Scope}");
            if (d.AsOf is { } asOf) about.Add($"as of {asOf:yyyy-MM-dd}");
            if (!string.IsNullOrEmpty(d.Source)) about.Add($"source: {d.Source}");
            hits.Add(new Hit($"kb_document:{d.Id}", "kb_document", s,
                $"[kb_document:{d.Id}] {d.Type} · {d.Title}{(flags.Count > 0 ? " (" + string.Join(", ", flags) + ")" : "")}\n{BestPassage(terms, d.Content, 900)}"
                + (about.Count > 0 ? $"\n({string.Join("; ", about)})" : "")));
        }
        foreach (var p in ctx.KbProjects)
        {
            var s = Score(terms, p.Name + " " + p.Customer) * 2 + Score(terms, string.Join(' ', p.Technologies) + " " + p.Industry) * 2 + Score(terms, p.Summary + " " + p.Outcome);
            if (s <= 0) continue;
            var team = string.Join(", ", p.ExpertIds.Select(id => ctx.Experts.FirstOrDefault(e => e.Id == id)?.Name).Where(n => n is not null));
            hits.Add(new Hit($"kb_project:{p.Id}", "kb_project", s,
                $"[kb_project:{p.Id}] {p.Name} · {p.Customer} · {p.Industry} · {p.Year} · reference {(p.ReferenceApproved ? "APPROVED for quoting" : "NOT approved for quoting")}\n" +
                $"Technologies: {string.Join(", ", p.Technologies)}\nSummary: {EventWriter.Trim(p.Summary, 600)}\nOutcome: {EventWriter.Trim(p.Outcome, 300)}" +
                (team.Length > 0 ? $"\nTeam: {team}" : "")));
        }
        foreach (var e in ctx.Experts)
        {
            var skills = string.Join(", ", e.Skills.Select(k => $"{k.Skill} L{k.Level}"));
            var s = Score(terms, e.Name + " " + e.RoleTitle + " " + e.Role) * 2 + Score(terms, skills + " " + e.Team) * 1.5 + Score(terms, e.Bio) * 0.7;
            if (s <= 0) continue;
            hits.Add(new Hit($"expert:{e.Id}", "expert", s * 0.8,
                $"[expert:{e.Id}] {e.Name} · {e.RoleTitle} · {e.Team} · {e.Location} · allocation {e.AllocationPct} %" +
                (e.AvailableFrom is { } af ? $" · available from {af:yyyy-MM-dd}" : "") + $"\nSkills: {skills}\nLanguages: {string.Join(", ", e.Languages)}\n{EventWriter.Trim(e.Bio, 300)}"));
        }
        foreach (var f in ctx.Materials.Where(m => sectionIdForMaterials is null || m.SectionId == sectionIdForMaterials))
            foreach (var (page, passage) in Passages(f.Text))
            {
                var s = Score(terms, passage);
                if (s > 0) hits.Add(new Hit($"material:{f.Id}", "material", s, $"[material:{f.Id}] {f.FileName}{(page > 0 ? $" p.{page}" : "")}\n{passage}"));
            }
        foreach (var f in ctx.RfpFiles)
            foreach (var (page, passage) in Passages(f.Text))
            {
                var s = Score(terms, passage);
                if (s > 0) hits.Add(new Hit($"rfp:{f.Id}", "rfp", s * 0.9, $"[rfp {f.FileName}{(page > 0 ? $" p.{page}" : "")}]\n{passage}"));
            }

        // at most two passages from the same file
        return hits.OrderByDescending(h => h.Score)
            .GroupBy(h => h.Ref).SelectMany(g => g.Take(2))
            .OrderByDescending(h => h.Score).Take(max).ToList();
    }

    /// <summary>Matching passages of the given files, verbatim (quotes can be taken from them literally).</summary>
    public static List<Hit> SearchFiles(IEnumerable<ProjectFile> files, string query, string kind, int max = 5)
    {
        var terms = Terms(query);
        var hits = new List<Hit>();
        foreach (var f in files)
        {
            var label = kind == "rfp" ? $"rfp {f.FileName}" : $"material:{f.Id} {f.FileName}";
            foreach (var (page, passage) in Passages(f.Text))
            {
                var s = terms.Count == 0 ? 0.01 : Score(terms, passage);
                if (s > 0) hits.Add(new Hit(kind == "rfp" ? $"rfp:{f.Id}" : $"material:{f.Id}", kind, s, $"[{label}{(page > 0 ? $" p.{page}" : "")}]\n{passage}"));
            }
        }
        return terms.Count == 0 ? hits.Take(max).ToList() : hits.OrderByDescending(h => h.Score).Take(max).ToList();
    }

    public static string Format(IReadOnlyList<Hit> hits) => hits.Count == 0 ? "No results." : string.Join("\n\n---\n\n", hits.Select(h => h.Text));

    private static readonly Regex PageRx = new(@"\[page (\d+)\]", RegexOptions.Compiled);

    /// <summary>Splits text into ~800 char passages on paragraph boundaries, tracking "[page N]" markers.</summary>
    public static IEnumerable<(int Page, string Text)> Passages(string text, int size = 800)
    {
        if (string.IsNullOrWhiteSpace(text)) yield break;
        var page = 0;
        var sb = new StringBuilder();
        var startPage = 0;
        foreach (var raw in Regex.Split(text, @"\n\s*\n|\r\n\s*\r\n"))
        {
            var para = raw.Trim();
            if (para.Length == 0) continue;
            var pm = PageRx.Matches(para);
            if (sb.Length > 0 && sb.Length + para.Length > size)
            {
                yield return (startPage, sb.ToString());
                sb.Clear();
            }
            if (sb.Length == 0) startPage = pm.Count > 0 && pm[0].Index == 0 ? int.Parse(pm[0].Groups[1].Value) : page;
            if (pm.Count > 0) page = int.Parse(pm[^1].Groups[1].Value);
            if (para.Length > size * 2)
            {
                // very long paragraph (e.g. a PDF page without blank lines): split by lines
                foreach (var chunk in ChunkLines(para, size)) yield return (startPage, chunk);
                startPage = page;
                continue;
            }
            if (sb.Length > 0) sb.Append("\n\n");
            sb.Append(para);
        }
        if (sb.Length > 0) yield return (startPage, sb.ToString());
    }

    private static IEnumerable<string> ChunkLines(string para, int size)
    {
        var sb = new StringBuilder();
        foreach (var line in para.Split('\n'))
        {
            if (sb.Length > 0 && sb.Length + line.Length > size) { yield return sb.ToString().Trim(); sb.Clear(); }
            sb.Append(line).Append('\n');
            while (sb.Length > size * 2) { yield return sb.ToString(0, size); sb.Remove(0, size); }
        }
        if (sb.ToString().Trim().Length > 0) yield return sb.ToString().Trim();
    }

    private static string BestPassage(IReadOnlyList<string> terms, string text, int max)
    {
        if (text.Length <= max) return text;
        var best = Passages(text, max - 100).Select(p => p.Text).OrderByDescending(p => Score(terms, p)).FirstOrDefault() ?? text[..max];
        return EventWriter.Trim(best, max);
    }

    // ---------- quote checking ----------

    private static readonly Regex Ws = new(@"\s+", RegexOptions.Compiled);

    /// <summary>Whitespace normalisation plus typographic variants (dashes, quotes) and markdown emphasis marks.</summary>
    public static string NormWs(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s)
            switch (c)
            {
                case '­' or '*' or '`': break;   // soft hyphen, markdown emphasis
                case ' ' or ' ' or ' ': sb.Append(' '); break;
                case '‐' or '‑' or '‒' or '–' or '—' or '−': sb.Append('-'); break;
                case '‘' or '’' or '‚': sb.Append('\''); break;
                case '“' or '”' or '„': sb.Append('"'); break;
                case '…': sb.Append("..."); break;
                default: sb.Append(c); break;
            }
        return Ws.Replace(sb.ToString(), " ").Trim();
    }

    public static bool ContainsQuote(string text, string quote)
    {
        var q = NormWs(quote).Trim('"', '\'', ' ', '.', '…');
        if (q.Length < 8) return false;
        return NormWs(text).Contains(q, StringComparison.Ordinal);
    }
}
