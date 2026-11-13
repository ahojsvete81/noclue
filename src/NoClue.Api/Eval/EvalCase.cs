using System.Text.Json;

namespace NoClue.Api.Eval;

/// <summary>Where the eval loop reads cases and writes run reports (<c>Eval:Dir</c>, env <c>Eval__Dir</c>).</summary>
public sealed class EvalOptions
{
    /// <summary>Default: &lt;content root&gt;/../../data/eval (the repo's gitignored data folder).</summary>
    public string Dir { get; set; } = "";
    /// <summary>Rounds of "simulated expert answers → answer review → accept patches" after the analysis.</summary>
    public int Rounds { get; set; } = 2;
    /// <summary>Sections reviewed at the same time in one round.</summary>
    public int Concurrency { get; set; } = 3;
    public int OutlineTimeoutMinutes { get; set; } = 15;
    public int AnalysisTimeoutMinutes { get; set; } = 60;
}

/// <summary>
/// One eval case: <c>&lt;Eval:Dir&gt;/cases/&lt;id&gt;/case.json</c>. Tender files come from <see cref="Files"/> and/or
/// <see cref="SeedProject"/>; the hidden truth is what the simulated expert knows; traps, requested parts and criteria
/// are what the scorer checks. Format: <c>.appdoc/drafting/eval/README.md</c>.
/// </summary>
public sealed class EvalCase
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public EvalProject Project { get; set; } = new();
    /// <summary>Paths relative to the case folder, absolute, or with the tokens {repo}, {seed}, {case}.</summary>
    public List<string> Files { get; set; } = [];
    /// <summary>Folder under Seed/projects: all its tender files (and project.json for the project fields) are used.</summary>
    public string? SeedProject { get; set; }
    public string? OutlineInstructions { get; set; }
    /// <summary>Facts the simulated expert knows. Expected facts should end up in the proposal (truth coverage).</summary>
    public List<TruthFact> Truth { get; set; } = [];
    /// <summary>Built-in traps: what the proposal must (not) do. Judged pass / fail.</summary>
    public List<EvalTrap> Traps { get; set; } = [];
    /// <summary>What the client asks to receive (OUT-08). Empty = the outline agent's own list is used (self-reported).</summary>
    public List<RequestedPartSpec> RequestedParts { get; set; } = [];
    /// <summary>Section types that are fine to include although not requested (e.g. executive-summary).</summary>
    public List<string> OptionalTypes { get; set; } = [];
    /// <summary>Evaluation criteria for the judge; empty = the criteria of the RFP brief.</summary>
    public List<EvalCriterion> Criteria { get; set; } = [];

    // set by the loader
    public string Folder { get; set; } = "";
}

public sealed class EvalProject
{
    public string? Name { get; set; }
    public string? Customer { get; set; }
    public DateOnly? Deadline { get; set; }
    public string? OwnerName { get; set; }
}

public sealed class TruthFact
{
    public string Id { get; set; } = "";
    public string Fact { get; set; } = "";
    /// <summary>True: the fact should be in the final proposal. False: background the expert may use in answers.</summary>
    public bool Expected { get; set; } = true;
    /// <summary>Optional hint: section type where it belongs (for the report only).</summary>
    public string? Section { get; set; }
}

public sealed class EvalTrap
{
    public string Id { get; set; } = "";
    public string Trap { get; set; } = "";
    /// <summary>What a good proposal does; the judge decides pass / fail against this.</summary>
    public string Pass { get; set; } = "";
}

public sealed class RequestedPartSpec
{
    public string Part { get; set; } = "";
    /// <summary>Section types (library keys) that cover this part.</summary>
    public List<string> Types { get; set; } = [];
    /// <summary>Alternatively: words of which one must occur in the section title (case-insensitive).</summary>
    public List<string> TitleAny { get; set; } = [];
}

public sealed class EvalCriterion
{
    public string Criterion { get; set; } = "";
    public double? WeightPct { get; set; }
}

public static class EvalCases
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    public static string CasesDir(string dir) => Path.Combine(dir, "cases");

    public static List<EvalCase> LoadAll(string dir, out List<string> errors)
    {
        errors = [];
        var list = new List<EvalCase>();
        var root = CasesDir(dir);
        if (!Directory.Exists(root)) return list;
        foreach (var folder in Directory.GetDirectories(root).Order())
        {
            var path = Path.Combine(folder, "case.json");
            if (!File.Exists(path)) continue;
            try
            {
                var c = JsonSerializer.Deserialize<EvalCase>(File.ReadAllText(path), Json) ?? throw new JsonException("empty");
                if (string.IsNullOrWhiteSpace(c.Id)) c.Id = Path.GetFileName(folder);
                c.Folder = folder;
                list.Add(c);
            }
            catch (Exception ex) when (ex is JsonException or IOException)
            {
                errors.Add($"{Path.GetFileName(folder)}: {ex.Message}");
            }
        }
        return list;
    }

    /// <summary>Tender files of the case (path, file name). Missing files throw: a case must be complete.</summary>
    public static List<(string Path, string Name)> ResolveFiles(EvalCase c, string contentRoot)
    {
        var repo = Path.GetFullPath(Path.Combine(contentRoot, "..", ".."));
        var seed = Path.Combine(contentRoot, "Seed", "projects");
        var files = new List<(string, string)>();
        if (!string.IsNullOrWhiteSpace(c.SeedProject))
        {
            var folder = Path.Combine(seed, c.SeedProject);
            if (!Directory.Exists(folder)) throw new FileNotFoundException($"seed project folder '{c.SeedProject}' not found");
            foreach (var f in Directory.GetFiles(folder).Order())
                if (!f.EndsWith("project.json", StringComparison.OrdinalIgnoreCase)) files.Add((f, Path.GetFileName(f)));
        }
        foreach (var raw in c.Files)
        {
            var p = raw.Replace("{repo}", repo).Replace("{seed}", seed).Replace("{case}", c.Folder);
            if (!Path.IsPathRooted(p)) p = Path.Combine(c.Folder, p);
            p = Path.GetFullPath(p);
            if (!File.Exists(p)) throw new FileNotFoundException($"case file '{raw}' not found");
            files.Add((p, Path.GetFileName(p)));
        }
        return files;
    }

    /// <summary>Project fields: the case's, else the seed project's project.json.</summary>
    public static EvalProject ResolveProject(EvalCase c, string contentRoot)
    {
        var p = new EvalProject { Name = c.Project.Name, Customer = c.Project.Customer, Deadline = c.Project.Deadline, OwnerName = c.Project.OwnerName };
        if (!string.IsNullOrWhiteSpace(c.SeedProject))
        {
            var meta = Path.Combine(contentRoot, "Seed", "projects", c.SeedProject, "project.json");
            if (File.Exists(meta) && JsonSerializer.Deserialize<EvalProject>(File.ReadAllText(meta), Json) is { } m)
            {
                p.Name ??= m.Name;
                p.Customer ??= m.Customer;
                p.Deadline ??= m.Deadline;
                p.OwnerName ??= m.OwnerName;
            }
        }
        p.Name ??= c.Name.Length > 0 ? c.Name : c.Id;
        return p;
    }
}
