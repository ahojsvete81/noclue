using System.Text;
using Microsoft.EntityFrameworkCore;

namespace NoClue.Api.Data;

/// <summary>
/// Outline templates per tender type (OUT-07): build a project's sections from a template, save a project's outline
/// as a template. Precedence when proposing: RFP structure → bid manager → template → generic default.
/// See .appdoc/outline/README.md.
/// </summary>
public static class Templates
{
    public const string TemplateItemPrefix = "tpl-";

    /// <summary>Built-in templates first (seed order), then saved ones newest first.</summary>
    public static async Task<List<OutlineTemplate>> ListAsync(NoClueDb db, CancellationToken ct = default)
    {
        var all = await db.OutlineTemplates.AsNoTracking().ToListAsync(ct);
        return all.Where(t => t.BuiltIn).OrderBy(t => t.Order)
            .Concat(all.Where(t => !t.BuiltIn).OrderByDescending(t => t.CreatedAt)).ToList();
    }

    /// <summary>
    /// Sections of a new project that starts from a template: the template's parts included in its order (title, form,
    /// instructions, budgets, checklist items), every other standard type present but excluded. Origin "template".
    /// </summary>
    public static List<Section> SectionsFor(int projectId, List<SectionConfig> library, OutlineTemplate t)
    {
        var sections = new List<Section>();
        var order = 0;
        foreach (var part in t.Parts)
        {
            var cfg = library.FirstOrDefault(c => c.Key == part.Type);
            if (cfg is null) continue;                                              // type removed from the library
            if (cfg.Key != Outline.CustomKey && sections.Any(s => s.ConfigKey == cfg.Key)) continue;
            if (cfg.Key == Outline.CustomKey && string.IsNullOrWhiteSpace(part.Instructions)) continue;
            var s = Outline.NewSection(cfg, projectId, included: true, SectionOrigin.Template);
            s.Order = order++;
            s.Title = string.IsNullOrWhiteSpace(part.Title) ? cfg.Title : part.Title.Trim();
            s.Instructions = string.IsNullOrWhiteSpace(part.Instructions) ? null : part.Instructions.Trim();
            s.OutputForm = OutputForm.Normalize(part.Form);
            s.BudgetPages = part.Pages is > 0 ? part.Pages : null;
            s.BudgetMinutes = part.Minutes is > 0 ? part.Minutes : null;
            s.ExtraChecklist = Outline.MergeItems([], part.Checklist.Select(x => (x, 1)), TemplateItemPrefix);
            Outline.SyncItems(s, Outline.EffectiveChecklist(cfg, s));
            s.OutlineReason = $"From the template \"{t.Title}\"";
            sections.Add(s);
        }
        foreach (var cfg in library.Where(c => c.Key != Outline.CustomKey && sections.All(s => s.ConfigKey != c.Key)))
        {
            var s = Outline.NewSection(cfg, projectId, included: false, SectionOrigin.Template);
            s.Order = 100 + order++;
            sections.Add(s);
        }
        Outline.Renumber(sections);
        return sections;
    }

    /// <summary>The included sections of a project as template parts (in outline order).</summary>
    public static List<TemplatePart> PartsFrom(IEnumerable<Section> sections) => sections
        .Where(s => s.Included).OrderBy(s => s.Order).ThenBy(s => s.Id)
        .Select(s => new TemplatePart
        {
            Type = s.ConfigKey,
            Title = s.Title,
            Form = s.OutputForm,
            Instructions = s.Instructions,
            Pages = s.BudgetPages,
            Minutes = s.BudgetMinutes,
            Checklist = s.ExtraChecklist.Select(i => (i.Weight > 1 ? "!" : "") + i.Text).ToList(),
        }).ToList();

    /// <summary>A key for a saved template: "saved-" + slug of the title, unique.</summary>
    public static string NewKey(string title, IEnumerable<string> existing)
    {
        var sb = new StringBuilder();
        foreach (var ch in title.Normalize(NormalizationForm.FormD).ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(ch)) sb.Append(ch);
            else if ((ch == ' ' || ch == '-' || ch == '_' || ch == '/') && sb.Length > 0 && sb[^1] != '-') sb.Append('-');
        }
        var slug = sb.ToString().Trim('-');
        if (slug.Length > 40) slug = slug[..40].Trim('-');
        var keys = existing.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var key = "saved-" + (slug.Length > 0 ? slug : "template");
        for (var n = 2; keys.Contains(key); n++) key = $"saved-{(slug.Length > 0 ? slug : "template")}-{n}";
        return key;
    }

    /// <summary>The template for the planner prompt: one line per part.</summary>
    public static string Format(OutlineTemplate t)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Template \"{t.Key}\" · {t.Title} · tender type {t.TenderType}{(t.BuiltIn ? "" : " · saved from an earlier proposal")} · {t.Description}");
        for (var i = 0; i < t.Parts.Count; i++)
        {
            var p = t.Parts[i];
            var budget = p.Pages is > 0 ? $" · max {p.Pages} p." : p.Minutes is > 0 ? $" · {p.Minutes} min" : "";
            sb.AppendLine($"  {i + 1}. {p.Type} · \"{p.Title}\" · {p.Form}{budget}" +
                          (string.IsNullOrWhiteSpace(p.Instructions) ? "" : $" · instructions: {p.Instructions}") +
                          (p.Checklist.Count == 0 ? "" : " · checklist: " + string.Join("; ", p.Checklist)));
        }
        return sb.ToString();
    }
}
