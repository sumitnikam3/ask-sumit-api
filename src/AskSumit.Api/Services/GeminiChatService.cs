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
                ["maxOutputTokens"] = 600
            }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"https://generativelanguage.googleapis.com/v1beta/models/{_model}:generateContent")
        {
            Content = JsonContent.Create(body)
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
        var text = json?["candidates"]?[0]?["content"]?["parts"]?[0]?["text"]?.GetValue<string>();

        return string.IsNullOrWhiteSpace(text)
            ? "Sorry, I couldn't answer that. Please try asking in a different way."
            : text.Trim();
    }
}
