using AskSumit.Api.Models;

namespace AskSumit.Api.Services;

public interface IChatService
{
    Task<string> AskAsync(string message, IReadOnlyList<ChatTurn> history, CancellationToken ct);
}

/// <summary>Thrown when the AI provider is busy or out of free quota.</summary>
public sealed class AiUnavailableException(string message) : Exception(message);
