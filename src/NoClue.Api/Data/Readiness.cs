namespace NoClue.Api.Data;

/// <summary>Readiness is computed from item states by the engine. The model never states a percentage.</summary>
public static class Readiness
{
    public static bool IsDone(string state) => state is ItemState.Sourced or ItemState.Approved;

    public static int Compute(IEnumerable<SectionItem> items)
    {
        var list = items.ToList();
        var total = list.Sum(i => Math.Max(1, i.Weight));
        if (total == 0) return 0;
        var done = list.Where(i => IsDone(i.State)).Sum(i => Math.Max(1, i.Weight));
        return (int)Math.Round(100.0 * done / total);
    }

    /// <summary>Recomputes ReadinessPct and a matching status (unless the section is approved or still drafting).</summary>
    public static void Apply(Section s)
    {
        s.ReadinessPct = Compute(s.Items);
        if (s.Status is SectionStatus.Approved or SectionStatus.Drafting or SectionStatus.Pending) return;
        s.Status = s.Items.Any(i => i.State == ItemState.Missing) || s.Questions.Any(q => q.Status == "open")
            ? SectionStatus.NeedsExpert
            : SectionStatus.ReadyForReview;
    }
}
