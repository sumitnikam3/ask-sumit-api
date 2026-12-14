namespace AskSumit.Api.Models;

/// <summary>One previous turn of the conversation, sent back by the browser.</summary>
public sealed record ChatTurn(string Role, string Text);

/// <summary>Request body for POST /api/chat.</summary>
public sealed record ChatRequest(string Message, List<ChatTurn>? History);

/// <summary>Response body for POST /api/chat.</summary>
public sealed record ChatResponse(string Reply);
