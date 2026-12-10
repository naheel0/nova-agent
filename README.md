# NOVA.Agent

The agent core of [NOVA](docs/privacy.md) — a privacy-first, local-first personal
assistant. This repository is the traced slice built for the
[Sentry Agent Tracing Challenge](https://dev.to/challenges/sentry-2026-12-02).

It runs the same instruction on a **local model (Ollama)** and a **cloud model**
(any OpenAI-compatible endpoint) through one `IChatClient` abstraction, executes
local tools, stores history in SQLite, and sends **scrubbed** agent traces to
Sentry.

## Privacy model

| Env var | Effect |
|---|---|
| `NOVA_LOCAL_ONLY=1` | Blocks cloud providers and all telemetry egress |
| `NOVA_TELEMETRY_CONSENT=1` | Required before Sentry is initialised at all |
| `NOVA_TELEMETRY_CONTENT=1` | Include prompt/response text in spans (off by default) |

If consent is missing, `SentrySdk.Init()` is never called, so the SDK cannot open a
socket. That is the enforcement point, not a UI toggle.

## Run

```bash
cp .env.example .env      # then edit
dotnet run --project src/NOVA.Agent -- "What is (17*23)+5, and what time is it?"
```

## What gets traced

- One `agent.run` transaction per request
- `gen_ai` spans for each model call (latency, model, input/output tokens)
- Spans for each tool call (`calculate`, `get_time`, `search_notes`, `save_note`)
- Errors from failed tool calls, with request/user data stripped
