using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using AskSumit.Api.Models;

namespace AskSumit.Api.Services;

/// <summary>
/// Calls the Google Gemini REST API (generateContent).
/// Docs: https://ai.google.dev/api/generate-content
/// </summary>
public sealed class GeminiChatService(HttpClient http, KnowledgeBase knowledge, IConfiguration config,
    ILogger<GeminiChatService> logger) : IChatService
{
    private readonly string _model = config["GEMINI_MODEL"] ?? "gemini-3.5-flash-lite";
    private readonly string _apiKey = config["GEMINI_API_KEY"]
        ?? throw new InvalidOperationException("GEMINI_API_KEY is not configured.");

    public async Task<string> AskAsync(string message, IReadOnlyList<ChatTurn> history, CancellationToken ct)
    {
        var contents = new JsonArray();
        foreach (var turn in history)
        {
            contents.Add(new JsonObject
            {
                ["role"] = turn.Role == "user" ? "user" : "model",
                ["parts"] = new JsonArray(new JsonObject { ["text"] = turn.Text })
            });
        }
        contents.Add(new JsonObject
        {
            ["role"] = "user",
            ["parts"] = new JsonArray(new JsonObject { ["text"] = message })
        });

        var body = new JsonObject
        {
            ["system_instruction"] = new JsonObject
            {
                ["parts"] = new JsonArray(new JsonObject { ["text"] = knowledge.BuildSystemPrompt() })
            },
            ["contents"] = contents,
            ["generationConfig"] = new JsonObject
            {
                ["temperature"] = 0.8,
                ["maxOutputTokens"] = 1024
            }
        };

        // Gemini occasionally returns a cut-off or split answer, so retry once if it looks incomplete.
        for (var attempt = 1; ; attempt++)
        {
            var (text, finishReason) = await CallGeminiAsync(body, ct);
            var looksComplete = text.Length >= 40 && finishReason is null or "STOP";
            if (looksComplete || attempt == 2)
            {
                return string.IsNullOrWhiteSpace(text)
                    ? "Sorry, I couldn't answer that. Please try asking in a different way."
                    : text;
            }
            logger.LogWarning("Short or incomplete Gemini reply ({Length} chars, finishReason {Reason}); retrying.",
                text.Length, finishReason);
        }
    }

    private async Task<(string Text, string? FinishReason)> CallGeminiAsync(JsonObject body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"https://generativelanguage.googleapis.com/v1beta/models/{_model}:generateContent")
        {
            Content = JsonContent.Create(body.DeepClone())
        };
        request.Headers.Add("x-goog-api-key", _apiKey);

        using var response = await http.SendAsync(request, ct);

        if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
            throw new AiUnavailableException("The AI is busy right now. Please try again in a minute.");

        if (!response.IsSuccessStatusCode)
        {
            var error = await response.Content.ReadAsStringAsync(ct);
            logger.LogError("Gemini returned {Status}: {Error}", (int)response.StatusCode, error);
            throw new AiUnavailableException("The AI service is not available right now.");
        }

        var json = await response.Content.ReadFromJsonAsync<JsonNode>(cancellationToken: ct);
        var candidate = json?["candidates"]?[0];

        // The answer can be split across several parts; join every text part (skip "thought" parts).
        var parts = candidate?["content"]?["parts"]?.AsArray() ?? new JsonArray();
        var text = string.Concat(parts
            .Where(p => p?["thought"]?.GetValue<bool>() != true)
            .Select(p => p?["text"]?.GetValue<string>() ?? ""));

        return (text.Trim(), candidate?["finishReason"]?.GetValue<string>());
    }
}
