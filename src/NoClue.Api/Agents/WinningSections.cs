using System.Text;
using NoClue.Api.Data;

namespace NoClue.Api.Agents;

/// <summary>
/// DR-05: sections of proposals we won, kept in the knowledge base as documents of type <c>winning-section</c>.
/// The drafter gets the 1–2 nearest ones as a pattern for structure and tone. They are never a fact source: they are
/// left out of search_knowledge, of the figure corpus, and kb_document refs to them are rejected (see KnowledgeContext).
/// </summary>
public static class WinningSections
{
    /// <summary>Language name as returned by <see cref="SectionDrafter.DetectLanguage"/> → code stored on the document.</summary>
    public static string Code(string language) => language switch
    {
        "Czech" => "cs", "Slovak" => "sk", "Polish" => "pl", "German" => "de", _ => "en",
    };

    public static string Name(string? code) => code?.ToLowerInvariant() switch
    {
        "cs" => "Czech", "sk" => "Slovak", "pl" => "Polish", "de" => "German", "en" => "English", null or "" => "unknown", _ => code,
    };

    /// <summary>
    /// Approved examples of the same section type, in the RFP language when there are any (another language only as a
    /// fallback), ranked by keyword overlap with the section title,
    /// instructions and the RFP brief summary.
    /// </summary>
    public static List<KbDocument> Nearest(KnowledgeContext ctx, Section s, SectionConfig cfg, string language, int max = 2)
    {
        var lang = Code(language);
        var terms = KnowledgeSearch.Terms($"{s.Title} {cfg.Title} {s.Instructions} {RfpBrief.FromJson(ctx.Project.RfpBrief)?.Summary}");
        var sameType = ctx.WinningSections.Where(d => d.Approved && string.Equals(d.SectionKey, cfg.Key, StringComparison.OrdinalIgnoreCase)).ToList();
        // examples in the RFP language when there are any; another language only as a fallback
        var sameLang = sameType.Where(d => string.Equals(d.Language, lang, StringComparison.OrdinalIgnoreCase)).ToList();
        return (sameLang.Count > 0 ? sameLang : sameType)
            .Select(d => new { d, score = KnowledgeSearch.Score(terms, d.Title + " " + d.Content) })
            .OrderByDescending(x => x.score).ThenBy(x => x.d.Id)
            .Take(max).Select(x => x.d).ToList();
    }

    /// <summary>Prompt block: the examples verbatim, framed as a pattern that is never a source.</summary>
    public static string Block(List<KbDocument> examples, string language)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Winning sections (the same type of section from {(examples.Count == 1 ? "a proposal" : "proposals")} we won for OTHER clients). " +
                      "Use them as a pattern for structure and tone: the order of arguments, headings, how each claim is backed by proof, " +
                      "level of detail, sentence length, and closing elements (e.g. commitments the client can measure, a next step). Keep every " +
                      "part the instructions and the playbook require (they decide what this section covers); within that, shape the section " +
                      "like the example where it fits this RFP. The examples are NOT a source: never take facts, figures, dates, names, " +
                      "customers, technologies or claims from them, never cite them, do not copy their sentences. Everything you write still " +
                      "comes from this RFP, the knowledge base, materials and experts; the engine flags any figure that only an example " +
                      $"contains. Write in {language}.");
        var n = 0;
        foreach (var d in examples)
        {
            n++;
            sb.AppendLine($"<<<example {n}: \"{d.Title}\" (type {d.SectionKey}, {Name(d.Language)}){(string.IsNullOrWhiteSpace(d.WhyWon) ? "" : $" — why it won: {d.WhyWon}")}");
            sb.AppendLine(EventWriter.Trim(d.Content, 5000));
            sb.AppendLine($"example {n}>>>");
        }
        return sb.ToString();
    }
}
