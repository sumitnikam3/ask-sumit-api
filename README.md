# Ask Sumit: AI portfolio assistant

An AI chatbot on [my portfolio](https://sumitnikam3.github.io) that answers recruiters' questions about my experience, skills and projects. It's built with **.NET 8** and **Google Gemini**.

> Try it: open the portfolio and click **"Ask about Sumit"** in the bottom-right corner.

## How it works

```
Portfolio (GitHub Pages)  ──POST /api/chat──▶  ASP.NET Core 8 minimal API (Render, Docker)
                                                   │  system prompt + knowledge file
                                                   ▼
                                              Google Gemini API (generateContent)
```

- **Grounded answers:** All facts come from [`Knowledge/sumit-profile.md`](src/AskSumit.Api/Knowledge/sumit-profile.md). The system prompt tells the model to use only that knowledge, to never invent anything, and to point visitors to email or LinkedIn when it doesn't know.
- **Why not a vector database?** The knowledge is only a few thousand tokens, so the whole file goes in as context. That's simpler, cheaper and more accurate than retrieval at this size. The [AI Recruitment Assistant](https://github.com/sumitnikam3/ai-recruitment-assistant) project uses full RAG with vector search.
- **Cost and abuse protection:**
  - A per-IP rate limit (10 questions a minute) using the built-in `Microsoft.AspNetCore.RateLimiting`.
  - Questions are capped at 500 characters, and only the last 8 chat turns are sent to the model.
  - CORS only allows the portfolio's address.
  - The 429 and 503 errors from the AI become friendly messages.
- **Clean design:**
  - An `IChatService` interface, so the AI provider can be swapped (Gemini today; Azure OpenAI or Ollama later).
  - A typed `HttpClient` with a timeout.
  - ProblemDetails for unexpected errors.
- **Tests:** xUnit and `WebApplicationFactory` integration tests with a fake AI service. They cover validation, trimming the chat history, blocking role injection, the rate limit and AI outages.

## Run locally

```bash
# 1. Get a free key at https://aistudio.google.com/apikey
# 2. Store it in user-secrets (never commit keys)
cd src/AskSumit.Api
dotnet user-secrets init
dotnet user-secrets set GEMINI_API_KEY "<your-key>"
dotnet run
```

```bash
curl -X POST http://localhost:5000/api/chat -H "Content-Type: application/json" \
  -d '{"message":"What did Sumit do with MongoDB Atlas Search?"}'
```

Run the tests:

```bash
dotnet test
```

## Configuration

| Variable | Purpose | Default |
|---|---|---|
| `GEMINI_API_KEY` | Google AI Studio key (required) | none |
| `GEMINI_MODEL` | Gemini model | `gemini-3.5-flash-lite` |
| `ALLOWED_ORIGINS` | Comma-separated CORS origins | portfolio + localhost |
| `PORT` | Port to listen on (set by Render) | none |

## Deploy (free)

The API is deployed on **Render** as a Docker web service (see `render.yaml`). Free instances sleep after 15 minutes without traffic. The first question after that takes about a minute while the server wakes up, and the chat widget shows a "waking up" message during that time.

## Tech

C# · .NET 8 · ASP.NET Core minimal APIs · Rate limiting · CORS · HttpClientFactory · Google Gemini API · xUnit · Docker · Render
