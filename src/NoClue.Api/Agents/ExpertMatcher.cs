using NoClue.Api.Data;

namespace NoClue.Api.Agents;

public sealed record ExpertMatch(Expert? Owner, List<Expert> Backups, string Reason);

/// <summary>Evidence the matcher scores against: the RFP, past projects, and the load inside this project.</summary>
public sealed class RoutingContext
{
    public required List<Expert> Experts { get; init; }
    public required List<KbProject> KbProjects { get; init; }
    public required string RfpText { get; init; }      // folded (lowercase, no diacritics), whitespace normalised
    public required string RfpLanguage { get; init; }
    public required DateOnly DueDate { get; init; }
    /// <summary>Sections already owned per expert in this project (owner assignment, in section order).</summary>
    public Dictionary<int, int> Load { get; } = [];

    public static RoutingContext From(KnowledgeContext ctx)
    {
        var rfp = string.Join("\n", ctx.RfpFiles.Select(f => f.Text));
        return new RoutingContext
        {
            Experts = ctx.Experts, KbProjects = ctx.KbProjects,
            RfpText = KnowledgeSearch.NormWs(KnowledgeSearch.Fold(rfp)),
            RfpLanguage = SectionDrafter.ResolveLanguage(ctx),
            DueDate = DueDateFor(ctx.Project),
        };
    }

    public static DateOnly DueDateFor(Project p) => p.Deadline is { } d ? d.AddDays(-5) : DateOnly.FromDateTime(DateTime.UtcNow).AddDays(3);
}

/// <summary>
/// Deterministic routing (Playbooks/README.md, "Expert routing"): role / fallback role, skill minimum levels,
/// same_industry / same_technology evidence from the expert's past KB projects matched against the RFP,
/// rfp_language, free_capacity, load balancing within the project, availableFrom after the due date → backup only.
/// </summary>
public static class ExpertMatcher
{
    public const string NoExpertReason = "No expert found, task goes to the project owner";

    /// <summary>Routing rule used when a section has no playbook: the config's owner role and required skills.</summary>
    public static RoutingRule DefaultRule(SectionConfig c) => new()
    {
        Roles = string.IsNullOrWhiteSpace(c.OwnerRole) ? [] : [c.OwnerRole],
        Skills = c.RequiredSkills.Distinct().ToDictionary(s => s, _ => 1),
        Prefer = ["same_industry", "same_technology", "free_capacity", "rfp_language"],
        MaxSectionsPerExpert = 2,
    };

    private sealed record Scored(Expert Expert, double Score, bool Eligible, int Load, List<string> Factors);

    /// <param name="useLoad">Owner routing: apply load balancing (−3 per owned section, max per expert).</param>
    public static ExpertMatch Route(RoutingRule rule, RoutingContext ctx, bool useLoad)
    {
        var byRole = ctx.Experts.Where(e => rule.Roles.Contains(e.Role) || rule.FallbackRoles.Contains(e.Role)).ToList();
        var candidates = byRole.Count > 0 ? byRole
            : ctx.Experts.Where(e => e.Skills.Any(s => rule.Skills.ContainsKey(s.Skill))).ToList();
        if (candidates.Count == 0) return new ExpertMatch(null, [], NoExpertReason);

        var scored = candidates.Select(e => Score(e, rule, ctx, useLoad))
            .OrderByDescending(x => x.Score).ThenBy(x => x.Expert.AvailableFrom ?? DateOnly.MinValue).ThenBy(x => x.Expert.Id)
            .ToList();

        var max = Math.Max(1, rule.MaxSectionsPerExpert);
        var eligible = scored.Where(x => x.Eligible).ToList();
        // Above maxSectionsPerExpert only if nobody else qualifies.
        var underMax = useLoad ? eligible.Where(x => x.Load < max).ToList() : eligible;
        var best = underMax.FirstOrDefault() ?? eligible.FirstOrDefault();
        if (best is null)
            return new ExpertMatch(null, scored.Take(2).Select(x => x.Expert).ToList(),
                $"Nobody available by {ctx.DueDate:yyyy-MM-dd}, task goes to the project owner");

        var backups = scored.Where(x => x.Expert.Id != best.Expert.Id).Take(2).Select(x => x.Expert).ToList();
        return new ExpertMatch(best.Expert, backups, string.Join(" · ", best.Factors));
    }

    private static Scored Score(Expert e, RoutingRule rule, RoutingContext ctx, bool useLoad)
    {
        double score = 0;
        var factors = new List<string>();
        var title = string.IsNullOrWhiteSpace(e.RoleTitle) ? e.Role : e.RoleTitle;
        if (rule.Roles.Contains(e.Role)) { score += 10; factors.Add(title); }
        else if (rule.FallbackRoles.Contains(e.Role)) { score += 5; factors.Add($"{title} (fallback role)"); }
        else factors.Add(title);

        var skillFactors = new List<(int Level, string Text)>();
        foreach (var (skill, min) in rule.Skills)
        {
            var held = e.Skills.FirstOrDefault(s => s.Skill.Equals(skill, StringComparison.OrdinalIgnoreCase));
            if (held is null) score -= 5;
            else if (held.Level < min) score -= 3;
            else { score += 2 * held.Level; skillFactors.Add((held.Level, $"{held.Skill} L{held.Level}")); }
        }
        factors.AddRange(skillFactors.OrderByDescending(s => s.Level).Take(2).Select(s => s.Text));

        var prefer = rule.Prefer.Count > 0 ? rule.Prefer : ["free_capacity"];
        var past = ctx.KbProjects.Where(p => p.ExpertIds.Contains(e.Id)).OrderByDescending(p => p.Year).ToList();
        if (prefer.Contains("same_industry"))
        {
            var hits = past.Where(p => IndustryInRfp(p.Industry, ctx.RfpText)).ToList();
            if (hits.Count > 0)
            {
                score += Math.Min(6, 3 * hits.Count);
                factors.Add($"delivered {hits[0].Name} ({hits[0].Industry.ToLowerInvariant()})" + (hits.Count > 1 ? $" +{hits.Count - 1}" : ""));
            }
        }
        if (prefer.Contains("same_technology"))
        {
            var techs = past.SelectMany(p => p.Technologies).Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(t => TechInRfp(t, ctx.RfpText)).ToList();
            if (techs.Count > 0)
            {
                score += Math.Min(6, 2 * techs.Count);
                factors.Add("knows " + string.Join(", ", techs.Take(2)) + (techs.Count > 2 ? $" +{techs.Count - 2}" : ""));
            }
        }
        if (prefer.Contains("rfp_language") && !e.Languages.Contains(ctx.RfpLanguage, StringComparer.OrdinalIgnoreCase))
        {
            score -= 8;
            factors.Add($"no {ctx.RfpLanguage}");
        }
        var free = 100 - Math.Clamp(e.AllocationPct, 0, 100);
        if (prefer.Contains("free_capacity")) score += free / 20.0;
        factors.Add($"{free} % free");

        var load = useLoad ? ctx.Load.GetValueOrDefault(e.Id) : 0;
        if (load > 0) { score -= 3 * load; factors.Add($"owns {load} section{(load == 1 ? "" : "s")}"); }

        var eligible = e.AvailableFrom is not { } af || af <= ctx.DueDate;
        if (!eligible) factors.Add($"available only from {e.AvailableFrom:yyyy-MM-dd}");
        return new Scored(e, score, eligible, load, factors);
    }

    private static readonly HashSet<string> IndustryStop = ["and", "services", "public", "sector", "industry"];

    /// <summary>
    /// A significant word of the industry (e.g. "logistics", "retail") describes the client: it appears in the opening
    /// of the RFP (client background) or at least three times. A single clause mention ("7.10 Insurance") does not count.
    /// </summary>
    public static bool IndustryInRfp(string industry, string rfpFolded)
        => KnowledgeSearch.Tokens(industry).Where(t => t.Length >= 4 && !IndustryStop.Contains(t))
            .Any(t =>
            {
                var hits = WordHits(rfpFolded, t.Length > 6 ? t[..6] : t, prefix: true).Take(3).ToList();
                return hits.Count >= 3 || (hits.Count > 0 && hits[0] < 3000);
            });

    /// <summary>The technology name appears in the RFP (e.g. "SAP S/4HANA", "Azure API Management").</summary>
    public static bool TechInRfp(string tech, string rfpFolded)
    {
        var t = KnowledgeSearch.NormWs(KnowledgeSearch.Fold(tech));
        return t.Length >= 3 && ContainsWord(rfpFolded, t, prefix: false);
    }

    private static bool ContainsWord(string text, string word, bool prefix) => WordHits(text, word, prefix).Any();

    private static IEnumerable<int> WordHits(string text, string word, bool prefix)
    {
        for (var i = text.IndexOf(word, StringComparison.Ordinal); i >= 0; i = text.IndexOf(word, i + 1, StringComparison.Ordinal))
        {
            var startOk = i == 0 || !char.IsLetterOrDigit(text[i - 1]);
            var end = i + word.Length;
            var endOk = prefix || end >= text.Length || !char.IsLetterOrDigit(text[end]);
            if (startOk && endOk) yield return i;
        }
    }
}
