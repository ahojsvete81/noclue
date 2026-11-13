using System.Text.Json;
using NoClue.Api.Data;

namespace NoClue.Api.Agents;

/// <summary>
/// Deterministic audit of what the model claims (items, states, sources). Errors are collected for one correction
/// round; the normalised result already carries the downgrades, so after the correction round it is applied as is.
/// </summary>
public sealed class GroundingCheck(KnowledgeContext ctx, IReadOnlyCollection<string> expertTexts, int? sectionId, IReadOnlyCollection<string>? decisionItems = null, bool expertQuoteRequired = false)
{
    public const string NeedsDecisionNote = "needs expert decision";
    public List<string> Errors { get; } = [];

    private static readonly string[] ModelStates = [ItemState.Missing, ItemState.Drafted, ItemState.Sourced];

    /// <summary>Checks one item object {key, state, note, sources}. Returns state/note/sources after downgrades.</summary>
    public (string State, string? Note, List<SourceRef> Sources) CheckItem(JsonElement item, string key)
    {
        var state = AgentLoop.Str(item, "state").Trim().ToLowerInvariant();
        var note = AgentLoop.Str(item, "note");
        if (!ModelStates.Contains(state))
        {
            Errors.Add($"item '{key}': state must be missing, drafted or sourced (got '{state}')");
            state = ItemState.Drafted;
        }
        var sources = new List<SourceRef>();
        if (item.TryGetProperty("sources", out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var s in arr.EnumerateArray())
            {
                var (src, err) = CheckSource(s);
                if (err is not null) Errors.Add($"item '{key}': {err}");
                if (src is not null) sources.Add(src);
            }

        if (state == ItemState.Sourced && sources.Count == 0)
        {
            var hadAny = item.TryGetProperty("sources", out var a2) && a2.ValueKind == JsonValueKind.Array && a2.GetArrayLength() > 0;
            if (!hadAny) Errors.Add($"item '{key}': state sourced needs at least one source");
            state = ItemState.Drafted;
            note = AppendNote(note, hadAny ? "quote not found" : "no source");
        }
        // Decision items: an RFP quote only proves what the client asks, not Ardelin's position.
        if (state == ItemState.Sourced && decisionItems is not null && decisionItems.Contains(key, StringComparer.OrdinalIgnoreCase)
            && sources.All(x => x.Kind == "rfp"))
        {
            state = ItemState.Drafted;
            note = AppendNote(note, NeedsDecisionNote);
        }
        if (state == ItemState.Missing) sources.Clear();
        return (state, string.IsNullOrWhiteSpace(note) ? null : note, sources);
    }

    private static string AppendNote(string note, string add) => string.IsNullOrWhiteSpace(note) ? add : $"{note} ({add})";

    public (SourceRef? Source, string? Error) CheckSource(JsonElement s)
    {
        var kind = AgentLoop.Str(s, "kind").Trim().ToLowerInvariant();
        var rf = AgentLoop.Str(s, "ref").Trim();
        var quote = AgentLoop.Str(s, "quote");
        var src = new SourceRef { Kind = kind, Ref = rf, Quote = string.IsNullOrWhiteSpace(quote) ? null : quote.Trim() };
        switch (kind)
        {
            case "rfp":
                if (src.Quote is null) return (null, "rfp source needs a literal quote");
                if (!ctx.RfpFiles.Any(f => KnowledgeSearch.ContainsQuote(f.Text, src.Quote)))
                {
                    var mat = ctx.Materials.FirstOrDefault(m => (sectionId is null || m.SectionId == sectionId || m.SectionId is null) && KnowledgeSearch.ContainsQuote(m.Text, src.Quote));
                    if (mat is not null) return (new SourceRef { Kind = "material", Ref = $"material:{mat.Id}", Quote = src.Quote }, null);   // a material cited as RFP
                    return (null, $"quote not found in the RFP: \"{EventWriter.Trim(src.Quote, 80)}\" — copy it verbatim from read_rfp output");
                }
                if (string.IsNullOrEmpty(rf)) src.Ref = ctx.RfpFiles.FirstOrDefault()?.FileName ?? "rfp";
                return (src, null);
            case "material":
                if (src.Quote is null) return (null, "material source needs a literal quote");
                var mats = ctx.Materials.Where(m => sectionId is null || m.SectionId == sectionId || m.SectionId is null).ToList();
                var hit = mats.FirstOrDefault(f => KnowledgeSearch.ContainsQuote(f.Text, src.Quote));
                if (hit is null && ctx.RfpFiles.FirstOrDefault(f => KnowledgeSearch.ContainsQuote(f.Text, src.Quote)) is { } rfpFile)
                    return (new SourceRef { Kind = "rfp", Ref = rfpFile.FileName, Quote = src.Quote }, null);   // an RFP annex cited as material
                if (hit is null) return (null, $"quote not found in the materials: \"{EventWriter.Trim(src.Quote, 80)}\"");
                src.Ref = $"material:{hit.Id}";
                return (src, null);
            case "kb_document":
                if (ParseId(rf) is { } wid && ctx.WinningSections.Any(d => d.Id == wid))
                    return (null, $"kb_document:{wid} is a winning-section example (a pattern for structure and tone), never a source");
                if (ParseId(rf) is not { } did || ctx.Documents.All(d => d.Id != did)) return (null, $"kb_document ref '{rf}' does not exist");
                src.Ref = $"kb_document:{did}";
                return (src, null);
            case "kb_project":
                if (ParseId(rf) is not { } pid || ctx.KbProjects.All(p => p.Id != pid)) return (null, $"kb_project ref '{rf}' does not exist");
                src.Ref = $"kb_project:{pid}";
                return (src, null);
            case "expert":
                if (!expertQuoteRequired && ParseId(rf) is { } eid && ctx.Experts.Any(e => e.Id == eid)) { src.Ref = $"expert:{eid}"; return (src, null); }
                if (src.Quote is not null && expertTexts.Any(t => KnowledgeSearch.ContainsQuote(t, src.Quote))) return (src, null);
                if (expertQuoteRequired) return (null, $"expert source '{rf}' needs a quote copied verbatim from one of the answers");
                return (null, $"expert source '{rf}' must be an existing expert id (expert:<id>) or quote an expert's own statement verbatim");
            default:
                return (null, $"unknown source kind '{kind}' (use rfp, material, kb_document, kb_project, expert)");
        }
    }

    private static int? ParseId(string rf)
    {
        var tail = rf.Contains(':') ? rf[(rf.LastIndexOf(':') + 1)..] : rf;
        return int.TryParse(tail.Trim(), out var id) ? id : null;
    }
}
