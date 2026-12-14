using System.Threading.RateLimiting;
using AskSumit.Api.Models;
using AskSumit.Api.Services;
using Microsoft.AspNetCore.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

// Render (and most hosts) pass the port in the PORT environment variable.
var port = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrEmpty(port))
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");

builder.Services.AddSingleton<KnowledgeBase>();
builder.Services.AddHttpClient<IChatService, GeminiChatService>(c => c.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddProblemDetails();

// Only the portfolio (and local development) may call this API from a browser.
var allowedOrigins = (builder.Configuration["ALLOWED_ORIGINS"]
        ?? "https://sumitnikam3.github.io,http://localhost:5500,http://127.0.0.1:5500")
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(allowedOrigins)
    .WithMethods("GET", "POST")
    .WithHeaders("Content-Type")));

// Protect the free AI quota: 10 questions per minute per visitor IP.
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("chat", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ClientIp(ctx),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();

app.UseExceptionHandler();
app.UseCors();
app.UseRateLimiter();

app.MapGet("/", () => Results.Ok(new { name = "Ask Sumit API", status = "running", docs = "/health" }));
app.MapGet("/health", () => Results.Ok(new { status = "healthy" }));

app.MapPost("/api/chat", async (ChatRequest req, IChatService chat, CancellationToken ct) =>
{
    var message = req.Message?.Trim() ?? "";
    if (message.Length == 0)
        return Results.BadRequest(new { error = "Please type a question." });
    if (message.Length > ChatLimits.MaxMessageLength)
        return Results.BadRequest(new { error = $"Please keep questions under {ChatLimits.MaxMessageLength} characters." });

    // Keep only the last few valid turns to limit token usage.
    var history = (req.History ?? new List<ChatTurn>())
        .Where(t => !string.IsNullOrWhiteSpace(t.Text) && (t.Role is "user" or "model"))
        .TakeLast(ChatLimits.MaxHistoryTurns)
        .Select(t => t with { Text = t.Text.Length > 1500 ? t.Text[..1500] : t.Text })
        .ToList();

    try
    {
        var reply = await chat.AskAsync(message, history, ct);
        return Results.Ok(new ChatResponse(reply));
    }
    catch (AiUnavailableException ex)
    {
        return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
})
.RequireRateLimiting("chat");

app.Run();

// Render sits behind a proxy, so the real visitor IP is in X-Forwarded-For.
static string ClientIp(HttpContext ctx)
{
    var forwarded = ctx.Request.Headers["X-Forwarded-For"].ToString();
    if (!string.IsNullOrEmpty(forwarded))
        return forwarded.Split(',')[0].Trim();
    return ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}

public static class ChatLimits
{
    public const int MaxMessageLength = 500;
    public const int MaxHistoryTurns = 8;
}

// Lets the test project start the app with WebApplicationFactory<Program>.
public partial class Program;
