using NoClue.Api.Agents;

namespace NoClue.Api.Eval;

/// <summary>
/// Counts LLM calls and tokens per eval case. The case run sets <see cref="Current"/>; the background work it starts
/// (outline, analysis via Task.Run) inherits the async context, so every call made for the case is counted there.
/// Calls outside an eval case pass through unchanged.
/// </summary>
public sealed class MeteredLlmClient(LlmClient inner) : ILlmClient
{
    private static readonly AsyncLocal<LlmUsage?> Meter = new();

    public static LlmUsage? Current { get => Meter.Value; set => Meter.Value = value; }

    public string Model => inner.Model;

    public async Task<LlmResponse> ChatAsync(IReadOnlyList<LlmMessage> messages, IReadOnlyList<LlmToolDef> tools, string? forceTool, CancellationToken ct, string? reasoningEffort = null)
    {
        var r = await inner.ChatAsync(messages, tools, forceTool, ct, reasoningEffort);
        if (Meter.Value is { } u)
            lock (u)
            {
                u.Calls++;
                u.TokensIn += r.TokensIn;
                u.TokensOut += r.TokensOut;
            }
        return r;
    }
}
