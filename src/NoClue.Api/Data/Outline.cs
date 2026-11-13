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
