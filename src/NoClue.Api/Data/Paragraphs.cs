using System.Text.RegularExpressions;

namespace NoClue.Api.Data;

/// <summary>One paragraph of a section's markdown (see <see cref="Paragraphs.Split"/>).</summary>
/// <param name="Index">0-based position among the paragraphs (headings are not paragraphs).</param>
/// <param name="Heading">Text of the nearest preceding <c>#…</c> heading, null before the first heading.</param>
/// <param name="Kind">text | list | table | code</param>
public sealed record ContentParagraph(int Index, string? Heading, string Text, string Kind);

/// <summary>
/// The shared paragraph rule of the section workspace (W1 history, W2 expectations, W4 change markers):
/// the content is split on blank lines; heading lines (<c>#</c> … <c>######</c>) end a paragraph and are not
/// paragraphs themselves, they become the <c>heading</c> of the paragraphs below; a markdown table (lines starting
/// with <c>|</c>) or a list (lines starting with <c>-</c>, <c>*</c>, <c>+</c> or <c>1.</c>) is one paragraph even when
/// its rows / items are separated by blank lines; a fenced code block is one paragraph; a horizontal rule
/// (<c>---</c>) separates like a blank line.
/// </summary>
public static partial class Paragraphs
{
    [GeneratedRegex(@"^\s{0,3}(#{1,6})\s+(.*?)\s*#*\s*$")] private static partial Regex HeadingRx();
    [GeneratedRegex(@"^\s{0,3}([-*+]|\d{1,3}[.)])\s+")] private static partial Regex ListRx();
    [GeneratedRegex(@"^\s{0,3}(-{3,}|\*{3,}|_{3,})\s*$")] private static partial Regex RuleRx();
    [GeneratedRegex(@"^\s{0,3}(```|~~~)")] private static partial Regex FenceRx();
    [GeneratedRegex(@"\s+")] private static partial Regex SpaceRx();
    [GeneratedRegex(@"[\p{L}\p{N}]+")] private static partial Regex WordRx();

    public static List<ContentParagraph> Split(string? content)
    {
        var result = new List<(string? Heading, string Text, string Kind)>();
        if (string.IsNullOrWhiteSpace(content)) return [];
        var lines = content.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        string? heading = null;
        var block = new List<string>();
        var inFence = false;
        var mergeable = false;   // the last emitted paragraph is directly above (only blank lines between)

        void Flush()
        {
            if (block.Count == 0) return;
            var text = string.Join("\n", block).TrimEnd();
            block.Clear();
            if (text.Trim().Length == 0) return;
            var first = text.TrimStart();
            var kind = FenceRx().IsMatch(first) ? "code" : first.StartsWith('|') ? "table" : ListRx().IsMatch(first) ? "list" : "text";
            if (mergeable && result.Count > 0 && kind is "list" or "table" && result[^1].Kind == kind && result[^1].Heading == heading)
                result[^1] = (heading, result[^1].Text + "\n\n" + text, kind);
            else
                result.Add((heading, text, kind));
            mergeable = true;
        }

        foreach (var raw in lines)
        {
            var line = raw.TrimEnd();
            if (inFence)
            {
                block.Add(line);
                if (FenceRx().IsMatch(line)) { inFence = false; Flush(); }
                continue;
            }
            if (FenceRx().IsMatch(line))
            {
                Flush();
                block.Add(line);
                inFence = true;
                continue;
            }
            var h = HeadingRx().Match(line);
            if (h.Success)
            {
                Flush();
                heading = h.Groups[2].Value.Trim();
                mergeable = false;
                continue;
            }
            if (line.Trim().Length == 0 || RuleRx().IsMatch(line))
            {
                Flush();
                continue;
            }
            // a table row directly under text (or text under a table) starts a new paragraph
            if (block.Count > 0 && block[0].TrimStart().StartsWith('|') != line.TrimStart().StartsWith('|')) Flush();
            block.Add(line);
        }
        Flush();
        return result.Select((p, i) => new ContentParagraph(i, p.Heading, p.Text, p.Kind)).ToList();
    }

    /// <summary>Whitespace-insensitive form used to decide "unchanged".</summary>
    public static string Normalize(string? text) => SpaceRx().Replace(text ?? "", " ").Trim();

    /// <summary>Dice coefficient over the sets of lower-case words, 0..1 (1 = same words).</summary>
    public static double Similarity(string? a, string? b)
    {
        var x = Words(a);
        var y = Words(b);
        if (x.Count == 0 && y.Count == 0) return 1;
        if (x.Count == 0 || y.Count == 0) return 0;
        var common = x.Count(y.Contains);
        return 2.0 * common / (x.Count + y.Count);
    }

    private static HashSet<string> Words(string? s)
        => WordRx().Matches(s ?? "").Select(m => m.Value.ToLowerInvariant()).ToHashSet();

    /// <summary>
    /// Matches the paragraphs of a newer content to an older one: equal text first (in order), then by similarity —
    /// at least 0.35 under the same heading, 0.6 across headings — greedily, best first, ties by position.
    /// Returns for each new paragraph the index of its old paragraph, or -1 (new).
    /// </summary>
    public static int[] Match(IReadOnlyList<ContentParagraph> older, IReadOnlyList<ContentParagraph> newer)
    {
        var map = Enumerable.Repeat(-1, newer.Count).ToArray();
        var used = new bool[older.Count];
        var oldNorm = older.Select(p => Normalize(p.Text)).ToArray();
        for (var n = 0; n < newer.Count; n++)
        {
            var t = Normalize(newer[n].Text);
            for (var o = 0; o < older.Count; o++)
                if (!used[o] && oldNorm[o] == t) { map[n] = o; used[o] = true; break; }
        }
        var pairs = new List<(double Score, int Dist, int N, int O)>();
        for (var n = 0; n < newer.Count; n++)
        {
            if (map[n] >= 0) continue;
            for (var o = 0; o < older.Count; o++)
            {
                if (used[o]) continue;
                var sim = Similarity(newer[n].Text, older[o].Text);
                var sameHeading = string.Equals(newer[n].Heading, older[o].Heading, StringComparison.OrdinalIgnoreCase);
                if (sim < (sameHeading ? 0.35 : 0.6)) continue;
                pairs.Add((sim + (sameHeading ? 0.2 : 0), Math.Abs(n - o), n, o));
            }
        }
        foreach (var p in pairs.OrderByDescending(p => p.Score).ThenBy(p => p.Dist).ThenBy(p => p.N).ThenBy(p => p.O))
        {
            if (map[p.N] >= 0 || used[p.O]) continue;
            map[p.N] = p.O;
            used[p.O] = true;
        }
        return map;
    }
}
