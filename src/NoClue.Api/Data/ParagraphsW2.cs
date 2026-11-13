namespace NoClue.Api.Data;

/// <summary>
/// W2's copy of the shared paragraph rule (.appdoc/workspace/README.md, "Paragraphs"; the shared splitter is
/// Data/Paragraphs.cs owned by W1, the integrator unifies them): the content split on blank lines; a markdown table
/// or list is one paragraph (a loose list with blank lines between its items stays one); a fenced code block is one
/// paragraph; <c>Heading</c> is the nearest preceding <c>#…</c> heading text (a heading paragraph names itself).
/// </summary>
public static class ParagraphsW2
{
    public sealed record Paragraph(int Index, string? Heading, string Text);

    public static List<Paragraph> Split(string? content)
    {
        var blocks = new List<List<string>>();
        var current = new List<string>();
        var inFence = false;
        foreach (var raw in (content ?? "").Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.TrimStart().StartsWith("```")) inFence = !inFence;
            if (!inFence && line.Trim().Length == 0)
            {
                if (current.Count > 0) { blocks.Add(current); current = []; }
                continue;
            }
            current.Add(line);
        }
        if (current.Count > 0) blocks.Add(current);

        // a loose list (blank lines between items, or an indented continuation) stays one paragraph
        var merged = new List<List<string>>();
        foreach (var b in blocks)
        {
            if (merged.Count > 0 && IsList(merged[^1]) && (IsListLine(b[0]) || b[0].StartsWith("  ") || b[0].StartsWith('\t')))
                merged[^1].AddRange(b);
            else merged.Add(b);
        }

        var result = new List<Paragraph>();
        string? heading = null;
        foreach (var b in merged)
        {
            if (HeadingOf(b[0]) is { } h) heading = h;
            result.Add(new Paragraph(result.Count, heading, string.Join("\n", b)));
            foreach (var line in b.Skip(1))   // a heading inside the block heads the paragraphs after it
                if (HeadingOf(line) is { } h2) heading = h2;
        }
        return result;
    }

    private static string? HeadingOf(string line)
    {
        var t = line.TrimStart();
        if (!t.StartsWith('#')) return null;
        var h = t.TrimStart('#');
        return h.StartsWith(' ') && h.Trim().Length > 0 ? h.Trim() : null;
    }

    private static bool IsList(List<string> block) => block.Count > 0 && IsListLine(block[0]);

    private static bool IsListLine(string line)
    {
        var t = line.TrimStart();
        if (t.StartsWith("- ") || t.StartsWith("* ") || t.StartsWith("+ ")) return true;
        var i = 0;
        while (i < t.Length && char.IsDigit(t[i])) i++;
        return i > 0 && i < t.Length - 1 && (t[i] == '.' || t[i] == ')') && t[i + 1] == ' ';
    }
}
