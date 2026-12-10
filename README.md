# NOVA

A privacy-first, local-first personal AI assistant for Windows. Nothing leaves the
machine unless the user says so.

Built for the [Sentry Agent Tracing Challenge](https://dev.to/challenges/sentry-2026-12-02).
Submission write-up: [`docs/submission.md`](docs/submission.md).

## What is here

| Project | What it is |
|---|---|
| `src/NOVA.App` | .NET MAUI Blazor Hybrid desktop app — chat, documents, memory, settings, privacy center |
| `src/NOVA.Core` | Models, abstractions, settings, no I/O |
| `src/NOVA.Infrastructure` | SQLite/EF Core, providers, tools, documents, retrieval, privacy |
| `src/NOVA.Observability` | Sentry gate, AI tracing wrapper, local JSONL trace store |
| `src/NOVA.Agent` | Console harness that runs the same agent with one prompt |
| `tests/NOVA.Tests` | 23 tests over tools, settings, retrieval and privacy |

Screenshots and a 46-second demo are in [`docs/media`](docs/media).

## Privacy model

| Switch | Effect |
|---|---|
| Local-only mode | Cloud providers are never constructed; no telemetry egress |
| Telemetry consent | Required before `SentrySdk.Init()` is ever called |
| Prompt content in telemetry | Off by default — spans carry models, timings, tokens, status only |
| API keys | Stored with DPAPI, not in the database or config |

If consent is missing, `SentrySdk.Init()` is never called, so the SDK cannot open a
socket. That is the enforcement point, not a UI toggle. The privacy center also
exports and deletes everything NOVA has stored.

## Run

Needs .NET 10 with the `maui-windows` workload. Desktop:

```bash
dotnet build src/NOVA.App
src/NOVA.App/bin/Debug/net10.0-windows10.0.19041.0/win-x64/NOVA.App.exe
```

Console harness:

```bash
cp .env.example .env      # then edit
dotnet run --project src/NOVA.Agent -- "What is (17*23)+5, and what time is it?"
```

`NOVA.Agent` reads `NOVA_PROVIDER`, `NOVA_MODEL`, `NOVA_CLOUD_*`, `NOVA_LOCAL_ONLY`,
`NOVA_TELEMETRY_CONSENT` and `NOVA_TELEMETRY_CONTENT` from `.env`. The desktop app
reads `NOVA_CLOUD_*` once on first run, then stores settings in SQLite.

## What gets traced

- One `gen_ai.invoke_agent` transaction per request
- `gen_ai.chat` spans for each model round-trip (model, latency, input/output tokens)
- `gen_ai.execute_tool` spans for each tool call
- Failed tool calls, with request/user data stripped

Tools: `calculate`, `get_time`, `document_search`, `conversation_search`, plus notes
in the console harness.

## Documents

Import TXT, MD, CSV, JSON, PDF or DOCX. Text is chunked, embedded locally with a
signed feature-hashing embedder (384 dimensions, no downloads) and retrieved by
cosine similarity. It is lexical, not semantic — no embedding model is required, and
none of the content leaves the machine.

## Verify

```bash
dotnet test tests/NOVA.Tests
powershell -File scripts/verify.ps1     # 17 checks against the console slice
```
