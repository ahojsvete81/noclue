using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace NoClue.Api.Data;

/// <summary>
/// Section playbooks: Playbooks/&lt;sectionKey&gt;.md with YAML front matter (routing + inputs, read by code)
/// and a markdown body (instructions, read by the drafter and the assistant). See Playbooks/README.md.
/// Files are re-read when they change, so a playbook can be edited while the app runs.
/// </summary>
public class Playbook
{
    public string Key { get; set; } = "";
    public string Title { get; set; } = "";
    public int Version { get; set; } = 1;
    public string LearnedFrom { get; set; } = "";
    public RoutingRule Owner { get; set; } = new();
    public List<ContributorRule> Contributors { get; set; } = [];
    public PlaybookInputs Inputs { get; set; } = new();
    /// <summary>Items where Ardelin takes a position (price, legal stance, named people, committed dates).
    /// An RFP quote only proves what the client asks, so these cannot be `sourced` from RFP sources alone:
    /// they need an approved KB source, uploaded material or an expert answer, otherwise they stay `drafted`.</summary>
    public List<string> DecisionItems { get; set; } = [];

    [YamlIgnore] public string Body { get; set; } = "";      // markdown after the front matter
    [YamlIgnore] public string Markdown { get; set; } = "";  // whole file
}

public class RoutingRule
{
    public List<string> Roles { get; set; } = [];             // primary roles
    public List<string> FallbackRoles { get; set; } = [];
    public Dictionary<string, int> Skills { get; set; } = []; // skill → minimum level
    public List<string> Prefer { get; set; } = [];            // same_industry | same_technology | rfp_language | free_capacity
    public int MaxSectionsPerExpert { get; set; } = 2;        // load balancing inside one project
}

public class ContributorRule : RoutingRule
{
    public List<string> Items { get; set; } = [];             // checklist item keys this contributor answers
    public string Why { get; set; } = "";
}

public class PlaybookInputs
{
    public List<string> Rfp { get; set; } = [];               // what to look for in the RFP (search terms / signals)
    public List<string> Kb { get; set; } = [];                // knowledge base tags or document types
    public bool PastProjects { get; set; }                    // look for comparable past projects
    public List<string> Sections { get; set; } = [];          // other sections to read first
}

public static class Playbooks
{
    private static readonly IDeserializer Yaml = new DeserializerBuilder()
        .WithNamingConvention(CamelCaseNamingConvention.Instance)
        .IgnoreUnmatchedProperties()
        .Build();

    private static readonly Lock Gate = new();
    private static readonly Dictionary<string, (DateTime Stamp, Playbook Book)> Cache = [];

    public static string Folder(string contentRoot) => Path.Combine(contentRoot, "Playbooks");

    public static Playbook? Get(string contentRoot, string sectionKey)
    {
        var path = Path.Combine(Folder(contentRoot), sectionKey + ".md");
        if (!File.Exists(path)) return null;
        var stamp = File.GetLastWriteTimeUtc(path);
        lock (Gate)
        {
            if (Cache.TryGetValue(path, out var hit) && hit.Stamp == stamp) return hit.Book;
        }
        var book = Parse(File.ReadAllText(path), sectionKey);
        lock (Gate) Cache[path] = (stamp, book);
        return book;
    }

    public static List<Playbook> All(string contentRoot)
    {
        var dir = Folder(contentRoot);
        if (!Directory.Exists(dir)) return [];
        return Directory.GetFiles(dir, "*.md")
            .Select(Path.GetFileNameWithoutExtension)
            .Where(k => !string.Equals(k, "README", StringComparison.OrdinalIgnoreCase))
            .Select(k => Get(contentRoot, k!)!)
            .Where(b => b is not null)
            .ToList();
    }

    public static Playbook Parse(string markdown, string fallbackKey)
    {
        var text = markdown.Replace("\r\n", "\n");
        Playbook book = new();
        var body = text;
        if (text.StartsWith("---\n"))
        {
            var end = text.IndexOf("\n---", 4, StringComparison.Ordinal);
            if (end > 0)
            {
                book = Yaml.Deserialize<Playbook>(text[4..end]) ?? new Playbook();
                var after = text.IndexOf('\n', end + 4);
                body = after > 0 ? text[(after + 1)..] : "";
            }
        }
        if (string.IsNullOrWhiteSpace(book.Key)) book.Key = fallbackKey;
        book.Body = body.Trim();
        book.Markdown = markdown;
        return book;
    }
}
