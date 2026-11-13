using System.Text.Json;
using NoClue.Api.Data;

namespace NoClue.Api.Agents;

/// <summary>Result of one tool call: text for the model and a short summary for the event trace.</summary>
public sealed record ToolOutcome(string Result, string Summary);

/// <summary>A tool the profile allows. The handler gets the parsed arguments.</summary>
public sealed record AgentTool(string Name, string Description, string Schema, Func<JsonElement, Task<ToolOutcome>> Handler);

/// <summary>
/// Narrow run profile: system prompt + tool allowlist. Calls to anything else are rejected.
/// When <see cref="TerminalTool"/> is set the run ends when the model calls it and <see cref="OnTerminal"/>
/// accepts (returns null); a non-null return is an error list sent back to the model so it can correct itself.
/// Without a terminal tool the run ends with the model's plain text answer.
/// </summary>
public sealed class AgentProfile
{
    public required string Name { get; init; }
    public required string SystemPrompt { get; init; }
    public required IReadOnlyList<AgentTool> Tools { get; init; }
    public string? TerminalTool { get; init; }
    public string? TerminalDescription { get; init; }
    public string? TerminalSchema { get; init; }
    /// <summary>(argumentsJson, attempt) → null = accepted, otherwise error text for the model.</summary>
    public Func<JsonElement, int, Task<string?>>? OnTerminal { get; init; }
    public int MaxTurns { get; init; } = 12;
    /// <summary>Reasoning effort for this profile (low | medium | high); null = the configured default.</summary>
    public string? ReasoningEffort { get; init; }
}

public sealed record AgentRunResult(bool Finished, string? FinalText, int Turns);

/// <summary>Writes AgentEvents in their own short scope, so it is safe from any thread.</summary>
public sealed class EventWriter(IServiceScopeFactory scopes, ILogger<EventWriter> log)
{
    public async Task WriteAsync(int projectId, int? sectionId, string kind, string message)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<NoClueDb>();
            db.AgentEvents.Add(new AgentEvent { ProjectId = projectId, SectionId = sectionId, Kind = kind, Message = Trim(message, 900) });
            await db.SaveChangesAsync();
        }
        catch (Exception ex) { log.LogWarning(ex, "Event write failed"); }
    }

    public static string Trim(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";
}

public sealed class AgentLoop(ILlmClient llm, EventWriter events, ILogger<AgentLoop> log)
{
    /// <param name="label">Prefix of tool events, e.g. the section title.</param>
    public async Task<AgentRunResult> RunAsync(AgentProfile profile, List<LlmMessage> messages, int projectId, int? sectionId, string label, CancellationToken ct)
    {
        if (messages.Count == 0 || messages[0].Role != "system")
            messages.Insert(0, new LlmMessage("system", profile.SystemPrompt));

        var defs = profile.Tools.Select(t => new LlmToolDef(t.Name, t.Description, t.Schema)).ToList();
        if (profile.TerminalTool is not null)
            defs.Add(new LlmToolDef(profile.TerminalTool, profile.TerminalDescription ?? "", profile.TerminalSchema ?? "{\"type\":\"object\"}"));
        var byName = profile.Tools.ToDictionary(t => t.Name);
        var terminalAttempts = 0;

        for (var turn = 1; turn <= profile.MaxTurns; turn++)
        {
            // Last two turns: force the terminal tool so the run always ends with a result.
            var force = profile.TerminalTool is not null && turn >= profile.MaxTurns - 1 ? profile.TerminalTool : null;
            var resp = await llm.ChatAsync(messages, defs, force, ct, profile.ReasoningEffort);

            if (resp.ToolCalls.Count == 0)
            {
                if (profile.TerminalTool is null) return new AgentRunResult(true, resp.Content, turn);
                messages.Add(new LlmMessage("assistant", resp.Content));
                messages.Add(new LlmMessage("user", $"Finish by calling the tool {profile.TerminalTool} with the complete result."));
                continue;
            }

            messages.Add(new LlmMessage("assistant", resp.Content, resp.ToolCalls));
            var finished = false;
            foreach (var call in resp.ToolCalls)
            {
                string result;
                if (finished) { result = "Ignored: the run is already finished."; }
                else if (call.Name == profile.TerminalTool && profile.OnTerminal is not null)
                {
                    terminalAttempts++;
                    string? errors;
                    try
                    {
                        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(call.ArgumentsJson) ? "{}" : call.ArgumentsJson);
                        errors = await profile.OnTerminal(doc.RootElement.Clone(), terminalAttempts);
                    }
                    catch (JsonException ex) { errors = $"Arguments are not valid JSON: {ex.Message}"; }
                    if (errors is null)
                    {
                        finished = true;
                        result = "Accepted.";
                        await events.WriteAsync(projectId, sectionId, "tool", $"{label} · {call.Name} → accepted");
                    }
                    else
                    {
                        result = "Validation errors, fix them and call the tool again:\n" + errors;
                        await events.WriteAsync(projectId, sectionId, "tool", $"{label} · {call.Name} → needs correction ({errors.Split('\n').Length} issues)");
                    }
                }
                else if (!byName.TryGetValue(call.Name, out var tool))
                {
                    result = $"Error: tool '{call.Name}' is not available in profile {profile.Name}. Allowed: {string.Join(", ", defs.Select(d => d.Name))}.";
                    await events.WriteAsync(projectId, sectionId, "tool", $"{label} · {call.Name} → rejected (not in profile)");
                }
                else
                {
                    ToolOutcome outcome;
                    try
                    {
                        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(call.ArgumentsJson) ? "{}" : call.ArgumentsJson);
                        outcome = await tool.Handler(doc.RootElement.Clone());
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        log.LogWarning(ex, "Tool {Tool} failed", call.Name);
                        outcome = new ToolOutcome($"Error: {ex.Message}", "error");
                    }
                    result = outcome.Result;
                    await events.WriteAsync(projectId, sectionId, "tool", $"{label} · {call.Name}({ArgPreview(call.ArgumentsJson)}) → {outcome.Summary}");
                }
                messages.Add(new LlmMessage("tool", result, ToolCallId: call.Id));
            }
            if (finished) return new AgentRunResult(true, resp.Content, turn);
        }
        return new AgentRunResult(false, null, profile.MaxTurns);
    }

    private static string ArgPreview(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var vals = doc.RootElement.ValueKind == JsonValueKind.Object
                ? doc.RootElement.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.String).Select(p => $"\"{p.Value.GetString()}\"")
                : [];
            return EventWriter.Trim(string.Join(", ", vals), 80);
        }
        catch { return ""; }
    }

    public static string Str(JsonElement e, string name)
        => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
}
