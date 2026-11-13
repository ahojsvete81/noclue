using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace NoClue.Api.Agents;

public sealed class LlmOptions
{
    public string BaseUrl { get; set; } = "";
    public string Model { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public int MaxConcurrency { get; set; } = 3;
    /// <summary>Optional reasoning effort for reasoning models (low | medium | high). Dropped automatically if rejected.</summary>
    public string? ReasoningEffort { get; set; }
    public bool Ready => !string.IsNullOrWhiteSpace(BaseUrl) && !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(Model);
}

/// <summary>Role: system | user | assistant | tool.</summary>
public sealed record LlmMessage(string Role, string? Content, IReadOnlyList<LlmToolCall>? ToolCalls = null, string? ToolCallId = null);

public sealed record LlmToolDef(string Name, string Description, string ParametersJsonSchema);

public sealed record LlmToolCall(string Id, string Name, string ArgumentsJson);

public sealed record LlmResponse(string? Content, IReadOnlyList<LlmToolCall> ToolCalls, int TokensIn, int TokensOut, string FinishReason);

public interface ILlmClient
{
    string Model { get; }
    /// <param name="forceTool">When set, the model must call this tool (tool_choice = function).</param>
    /// <param name="reasoningEffort">Per-call override of <see cref="LlmOptions.ReasoningEffort"/> (low | medium | high).</param>
    Task<LlmResponse> ChatAsync(IReadOnlyList<LlmMessage> messages, IReadOnlyList<LlmToolDef> tools, string? forceTool, CancellationToken ct, string? reasoningEffort = null);
}

/// <summary>
/// Small OpenAI-compatible client (POST {BaseUrl}/chat/completions, tool calls, Bearer auth).
/// The API key is never logged or put into exception messages. Retries on 429/5xx (honours Retry-After).
/// Reasoning model: no temperature/top_p. Optional parameters the API rejects are dropped for the process lifetime.
/// </summary>
public sealed class LlmClient(IHttpClientFactory factory, LlmOptions options, ILogger<LlmClient> log) : ILlmClient
{
    public const string HttpClientName = "noclue-llm";
    private static readonly ConcurrentDictionary<string, bool> DroppedParams = new();
    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public string Model => options.Model;

    public async Task<LlmResponse> ChatAsync(IReadOnlyList<LlmMessage> messages, IReadOnlyList<LlmToolDef> tools, string? forceTool, CancellationToken ct, string? reasoningEffort = null)
    {
        if (!options.Ready) throw new InvalidOperationException("LLM is not configured (section Llm in appsettings.Local.json).");

        var http = factory.CreateClient(HttpClientName);
        var url = $"{options.BaseUrl.TrimEnd('/')}/chat/completions";
        const int maxAttempts = 5;
        for (var attempt = 1; ; attempt++)
        {
            var payload = BuildPayload(messages, tools, forceTool, reasoningEffort);
            using var msg = new HttpRequestMessage(HttpMethod.Post, url);
            msg.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);
            msg.Headers.Add("api-key", options.ApiKey);
            msg.Content = new StringContent(payload, Encoding.UTF8, "application/json");
            using var resp = await http.SendAsync(msg, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (resp.IsSuccessStatusCode) return Parse(body);

            var code = (int)resp.StatusCode;
            if (code == 400 && TryDropParam(body, payload)) { attempt--; continue; }
            var transient = code >= 500 || code == 429;
            if (!transient || attempt >= maxAttempts)
                throw new HttpRequestException($"LLM ({options.Model}) {code}: {body[..Math.Min(body.Length, 600)]}");
            var ra = resp.Headers.RetryAfter?.Delta?.TotalSeconds ?? 0;
            var delay = ra > 0 ? Math.Min(ra, 30) : 2 * attempt + Random.Shared.NextDouble();
            log.LogWarning("LLM {Code}, retry {Attempt} in {Delay:0.0}s", code, attempt, delay);
            await Task.Delay(TimeSpan.FromSeconds(delay), ct);
        }
    }

    private string BuildPayload(IReadOnlyList<LlmMessage> messages, IReadOnlyList<LlmToolDef> tools, string? forceTool, string? reasoningEffort)
    {
        var req = new JsonObject
        {
            ["model"] = options.Model,
            ["messages"] = new JsonArray(messages.Select(m =>
            {
                var o = new JsonObject { ["role"] = m.Role, ["content"] = m.Content };
                if (m.ToolCallId is not null) o["tool_call_id"] = m.ToolCallId;
                if (m.ToolCalls is { Count: > 0 })
                    o["tool_calls"] = new JsonArray(m.ToolCalls.Select(tc => (JsonNode)new JsonObject
                    {
                        ["id"] = tc.Id, ["type"] = "function",
                        ["function"] = new JsonObject { ["name"] = tc.Name, ["arguments"] = tc.ArgumentsJson },
                    }).ToArray());
                return (JsonNode)o;
            }).ToArray()),
        };
        if (tools.Count > 0)
        {
            req["tools"] = new JsonArray(tools.Select(t => (JsonNode)new JsonObject
            {
                ["type"] = "function",
                ["function"] = new JsonObject
                {
                    ["name"] = t.Name, ["description"] = t.Description,
                    ["parameters"] = JsonNode.Parse(t.ParametersJsonSchema),
                },
            }).ToArray());
            req["tool_choice"] = forceTool is null
                ? "auto"
                : new JsonObject { ["type"] = "function", ["function"] = new JsonObject { ["name"] = forceTool } };
        }
        var effort = string.IsNullOrWhiteSpace(reasoningEffort) ? options.ReasoningEffort : reasoningEffort;
        if (!string.IsNullOrWhiteSpace(effort) && !DroppedParams.ContainsKey("reasoning_effort"))
            req["reasoning_effort"] = effort;
        return req.ToJsonString(Json);
    }

    /// <summary>True when the rejected request carried an optional parameter the error names; it is dropped from now on.</summary>
    private bool TryDropParam(string body, string payload)
    {
        foreach (var p in new[] { "reasoning_effort" })
            if (payload.Contains($"\"{p}\"", StringComparison.Ordinal) && body.Contains(p, StringComparison.OrdinalIgnoreCase))
            {
                if (DroppedParams.TryAdd(p, true)) log.LogWarning("LLM rejected parameter {Param}; dropping it", p);
                return true;
            }
        return false;
    }

    private static LlmResponse Parse(string body)
    {
        var parsed = JsonSerializer.Deserialize<ChatResponse>(body, Json) ?? throw new InvalidOperationException("LLM: empty response.");
        var choice = parsed.Choices is { Count: > 0 } ? parsed.Choices[0] : throw new InvalidOperationException("LLM: response without choices.");
        var calls = choice.Message?.ToolCalls?
            .Where(tc => tc.Function is not null)
            .Select(tc => new LlmToolCall(tc.Id ?? Guid.NewGuid().ToString("N"), tc.Function!.Name ?? "", tc.Function.Arguments ?? "{}"))
            .ToList() ?? [];
        return new LlmResponse(choice.Message?.Content, calls, parsed.Usage?.PromptTokens ?? 0, parsed.Usage?.CompletionTokens ?? 0, choice.FinishReason ?? "");
    }

    private sealed class ChatResponse
    {
        [JsonPropertyName("choices")] public List<Choice>? Choices { get; set; }
        [JsonPropertyName("usage")] public Usage? Usage { get; set; }
    }
    private sealed class Choice
    {
        [JsonPropertyName("message")] public RespMessage? Message { get; set; }
        [JsonPropertyName("finish_reason")] public string? FinishReason { get; set; }
    }
    private sealed class RespMessage
    {
        [JsonPropertyName("content")] public string? Content { get; set; }
        [JsonPropertyName("tool_calls")] public List<ToolCall>? ToolCalls { get; set; }
    }
    private sealed class ToolCall
    {
        [JsonPropertyName("id")] public string? Id { get; set; }
        [JsonPropertyName("function")] public FunctionCall? Function { get; set; }
    }
    private sealed class FunctionCall
    {
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("arguments")] public string? Arguments { get; set; }
    }
    private sealed class Usage
    {
        [JsonPropertyName("prompt_tokens")] public int PromptTokens { get; set; }
        [JsonPropertyName("completion_tokens")] public int CompletionTokens { get; set; }
    }
}
