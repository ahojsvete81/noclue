using Microsoft.EntityFrameworkCore;

namespace NoClue.Api.Data;

/// <summary>
/// The outline of a proposal: which sections (types from SectionConfig) it has, in which order, with which titles.
/// Every type except "custom" occurs at most once per project; excluded sections keep their work.
/// See .appdoc/outline/README.md.
/// </summary>
public static class Outline
{
    public const string CustomKey = "custom";

    public static Section NewSection(SectionConfig c, int projectId, bool included, string origin) => new()
    {
        ProjectId = projectId,
        ConfigKey = c.Key,
        Number = c.Number,
        Order = c.Order,
        Title = c.Title,
        FillMode = c.FillMode,
        Status = SectionStatus.Pending,
        Version = 1,
        Included = included,
        Origin = origin,
        Items = c.Checklist.Select(i => new SectionItem { Key = i.Key, Text = i.Text, Weight = i.Weight, State = ItemState.Missing }).ToList(),
    };

    public const string RfpItemPrefix = "rfp-";
    public const string UserItemPrefix = "user-";

    /// <summary>The type's checklist plus the items this client explicitly asks for in this section.</summary>
    public static List<ChecklistItem> EffectiveChecklist(SectionConfig c, Section s)
        => c.Checklist.Concat(s.ExtraChecklist.Where(x => c.Checklist.All(b => b.Key != x.Key))).ToList();

    /// <summary>A copy of the config whose checklist is the section's effective checklist (for the drafter).</summary>
    public static SectionConfig WithChecklist(SectionConfig c, Section s) => new()
    {
        Key = c.Key, Number = c.Number, Order = c.Order, Title = c.Title, Content = c.Content, SourceInProcess = c.SourceInProcess,
        FilledBy = c.FilledBy, FillMode = c.FillMode, OwnerRole = c.OwnerRole, RequiredSkills = c.RequiredSkills,
        KnowledgeTags = c.KnowledgeTags, DependsOn = c.DependsOn, DefaultIncluded = c.DefaultIncluded, Summary = c.Summary,
        Checklist = EffectiveChecklist(c, s),
    };

    /// <summary>
    /// New client-specific items from texts (at most 8). An item whose text already exists keeps its key — so its state
    /// survives a re-proposal or an edit; a new text gets the next free key with the given prefix.
    /// </summary>
    public static List<ChecklistItem> MergeItems(List<ChecklistItem> existing, IEnumerable<(string Text, int Weight)> wanted, string prefix)
    {
        var used = new HashSet<string>(existing.Select(x => x.Key));
        var next = 1;
        string NextKey() { while (used.Contains($"{prefix}{next}")) next++; var k = $"{prefix}{next}"; used.Add(k); return k; }
        return wanted.Where(x => !string.IsNullOrWhiteSpace(x.Text)).Take(8)
            .Select(w => w.Text.Trim().StartsWith('!') ? (Text: w.Text.Trim().TrimStart('!').Trim(), Weight: Math.Max(2, w.Weight)) : (Text: w.Text.Trim(), Weight: Math.Clamp(w.Weight, 1, 3)))
            .Select(w => new ChecklistItem { Key = existing.FirstOrDefault(o => o.Text == w.Text)?.Key ?? NextKey(), Text = w.Text, Weight = w.Weight })
            .ToList();
    }

    /// <summary>
    /// Keeps the state of items whose key and text are unchanged, adds new or re-worded items as missing, drops removed
    /// ones. (A re-proposal may reuse a key such as rfp-1 for a different request; that must not inherit "sourced".)
    /// </summary>
    public static void SyncItems(Section s, List<ChecklistItem> checklist)
    {
        s.Items = checklist.Select(c => s.Items.FirstOrDefault(i => i.Key == c.Key && i.Text == c.Text) is { } old
            ? new SectionItem { Key = c.Key, Text = c.Text, Weight = c.Weight, State = old.State, Note = old.Note, Sources = old.Sources }
            : new SectionItem { Key = c.Key, Text = c.Text, Weight = c.Weight, State = ItemState.Missing }).ToList();
    }

    /// <summary>Numbers included sections 1..n in order (the cover letter stays unnumbered); excluded get no number.</summary>
    public static void Renumber(IEnumerable<Section> sections)
    {
        var n = 0;
        foreach (var s in sections.OrderBy(x => x.Included ? 0 : 1).ThenBy(x => x.Order).ThenBy(x => x.Id))
            s.Number = !s.Included ? "" : s.ConfigKey == "cover-letter" ? "–" : (++n).ToString();
    }

    /// <summary>Adds a (not included) section for every standard type the project does not have yet. Does not save.</summary>
    public static async Task<List<Section>> EnsureTypesAsync(NoClueDb db, int projectId, CancellationToken ct = default)
    {
        var configs = await db.SectionConfigs.AsNoTracking().OrderBy(c => c.Order).ToListAsync(ct);
        var sections = await db.Sections.Where(s => s.ProjectId == projectId).ToListAsync(ct);
        var maxOrder = sections.Count == 0 ? 0 : sections.Max(s => s.Order);
        foreach (var c in configs.Where(c => c.Key != CustomKey && sections.All(s => s.ConfigKey != c.Key)))
        {
            var s = NewSection(c, projectId, included: false, SectionOrigin.Default);
            s.Order = ++maxOrder;
            db.Sections.Add(s);
            sections.Add(s);
        }
        return sections;
    }
}
