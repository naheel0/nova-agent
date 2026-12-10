---
title: One Square Root Cost Me 2,734 Tokens: Debugging a Privacy-First .NET Agent with Sentry
published: false
tags: devchallenge, sentrychallenge, dotnet, ai
---

*This is a submission for the [Sentry Agent Tracing Challenge](https://dev.to/challenges/sentry-2026-12-02)*

## What I Built

[NOVA](https://github.com/naheel0/nova-agent) is a privacy-first, local-first personal
AI assistant. The rule I designed it around is simple: **nothing leaves the machine
unless the user says so.** It runs against a local model (Ollama) or any
OpenAI-compatible cloud endpoint, executes a small set of local tools, and keeps
conversation history in SQLite.

For this challenge I built the agent core: a .NET 10 app that puts a local
model and a cloud model behind one `IChatClient` from `Microsoft.Extensions.AI`,
runs four local tools (`calculate`, `get_time`, `search_notes`, `save_note`), and
sends agent traces to Sentry. It ships as both a console harness and a MAUI Blazor
desktop app — same agent, same tracing, with document retrieval, memory and a
privacy center around it.

That last part is the interesting bit. Tracing is only useful if telemetry leaves
the machine — which is exactly what a privacy-first product promises not to do.
I wanted to find out whether those two goals can coexist, and where they break.

**Harness:** .NET 10 console app, `Microsoft.Extensions.AI` 11.1.0,
`Sentry.Extensions.AI` 7.1.0.
**Models:** `deepseek/deepseek-v4.1-flash` (cloud, OpenAI-compatible) and
`qwen3.5:4b` (local, Ollama).

## Demo

The desktop app, asking for two tools in one turn — `calculate` then `get_time` —
then the privacy center showing exactly what left the machine:

https://github.com/naheel0/nova-agent/raw/master/docs/media/nova-demo.mp4

[![NOVA answering a tool-using prompt](media/app-10-chat-tools.png)](media/nova-demo.mp4)

The console equivalent of the same code path:

```
$ ./scripts/demo.ps1 cloud
========================================================================
PROMPT: What is (17*23)+5, and what time is it right now?
NOVA: (17*23)+5 = 396, and the current time is 2026-12-10 06:52:42 UTC.
  latency    : 9017 ms
  tokens     : in 1168 / out 85
```

## Code

Full source: **[github.com/naheel0/nova-agent](https://github.com/naheel0/nova-agent)**

The whole tracing setup is four calls. The order matters more than the code:

```csharp
// 1. Function invocation first, then trace the whole pipeline.
var pipeline = new ChatClientBuilder(rawChatClient)
    .UseFunctionInvocation()
    .Build();

var chat = pipeline.AddSentry(o =>
{
    o.Experimental.AgentName = "NOVA";
    o.Experimental.RecordInputs  = cfg.CapturePromptContentInTelemetry; // false by default
    o.Experimental.RecordOutputs = cfg.CapturePromptContentInTelemetry; // false by default
});

// 2. Tools need their own instrumentation or their spans never appear.
var options = new ChatOptions { ModelId = cfg.Model, Tools = tools }
    .AddSentryToolInstrumentation();
```

Plus `SentrySdk.Init(...)` with `TracesSampleRate = 1.0` and a `BeforeSend` that
strips `Request` and `User`.

## How I Traced My Agent with Sentry

**SDK:** `Sentry` 7.1.0 + `Sentry.Extensions.AI` 7.1.0. Agent tracing for .NET
works through `Microsoft.Extensions.AI`, so anything that implements `IChatClient`
(Ollama, OpenAI, Azure, Anthropic) is traced the same way.

**Where things show up.** Sentry's integration opens a `gen_ai.invoke_agent`
transaction per run and nests:

- `gen_ai.chat` — one per model round-trip, with `gen_ai.request.model`,
  `gen_ai.response.model`, and `gen_ai.usage.input_tokens` / `output_tokens`
- `gen_ai.execute_tool` — one per tool call, with `gen_ai.tool.name`

That's model calls, tool calls and token usage on a single trace, which is exactly
what the challenge asks for.

**The privacy gate.** Because NOVA must not phone home by default, Sentry is never
initialised without explicit consent:

```csharp
if (cfg.LocalOnly)          return (false, "local-only mode is on");
if (!cfg.TelemetryConsent)  return (false, "no telemetry consent");
SentrySdk.Init(...);
```

If `Init` is never called, the SDK cannot open a socket. The gate is the absence of
a call, not a boolean checked later.

**Metadata, not content.** `RecordInputs`/`RecordOutputs` are `false` by default.
The spans carry model names, timings, token counts and status — never prompt text,
tool arguments or model output. That's the trade-off I accepted: Sentry can tell me
*where* the agent got slow or broke, not *why* the model phrased something oddly.

### Three things that didn't work

**1. The model id leaked across providers.** `NOVA_MODEL` was set for the local run,
and the cloud path read it too:

```
HTTP 404 (api_error: model_not_found)
```

Local tags like `qwen3.5:4b` don't resolve on a cloud API. Fixed by reading
`NOVA_CLOUD_MODEL` first when `NOVA_PROVIDER=cloud`.

**2. I created a second, orphaned transaction.** I wrapped each run in my own
`agent.run` transaction. Sentry's integration *also* creates `gen_ai.invoke_agent`,
so every run produced two transactions and the useful one was buried. The fix was
to delete my transaction and set tags on the ambient scope instead:

```csharp
SentrySdk.ConfigureScope(scope =>
{
    scope.SetTag("nova.provider", cfg.Provider);
    scope.SetTag("nova.conversation_id", conversationId);
});
```

Less code, one trace, and the AI Agents dashboards got the data they expect.

**3. The desktop app answered with nothing.** Same agent, same tools, same model —
but the UI stored an empty assistant message. The console harness was fine, so the
bug was in wiring, not in tracing: I declared tools on `ChatOptions` and never added
`UseFunctionInvocation()` to the pipeline. The model returned a tool call, the
pipeline dropped it, and the response text was empty. One line:

```csharp
var chat = new ChatClientBuilder(rawChatClient)
    .UseFunctionInvocation()   // <- missing
    .Build();
```

The trace is what made it obvious. The console run for the same prompt had two model
round-trips with a completed tool result in between; the app run had one round-trip,
no tool execution, and an empty message. Same prompt, different trace shape — that
points at the pipeline, not the prompt or the model.

## What the Traces Showed

### 1. How the agent performs: local vs cloud

Five identical prompts through each provider.

| | Cloud (`deepseek-v4.1-flash`) | Local (`qwen3.5:4b`, CPU) |
|---|---|---|
| Latency (mean) | **10.6 s** | **165.7 s** |
| Latency (range) | 8.6 – 15.2 s | 124.9 – 206.6 s |
| Input tokens (mean) | 1,149 | 1,186 |
| Output tokens (mean) | 103 | 166 |

The latency gap is ~15×, and it is not a token problem — input token counts are
within 4% of each other. The gap is entirely generation speed on CPU. The local
model also spends roughly twice as many output tokens to say the same thing.

This is the number that decides NOVA's provider default. Tracing turned "local
feels slower" into "local is 15× slower and 2× chattier, so make cloud the default
and keep local for offline mode" — a product decision backed by data instead of
vibes.

<!-- Screenshot: AI Agents > Overview, showing both models side by side -->

### 2. What went wrong

I asked: *"What is the square root of 2 to 4 decimal places?"*

That should be one tool call. The trace showed **four model round-trips and three
tool calls — all three `internal_error`**:

```
chat           ok             chat deepseek-v4.1-flash    in:536  out:95
execute_tool   internal_error execute_tool calculate      <-- sqrt(2)
chat           ok             chat deepseek-v4.1-flash    in:593  out:89
execute_tool   internal_error execute_tool calculate      <-- retry, different syntax
chat           ok             chat deepseek-v4.1-flash    in:652  out:56
execute_tool   internal_error execute_tool calculate      <-- retry again
chat           ok             chat deepseek-v4.1-flash    in:707  out:112
```

Result: **2,488 input tokens, 27.3 s**, and this answer:

> The calculator tool kept erroring out on square-root expressions, so from
> knowledge: √2 ≈ 1.4142.

The agent gave up on the tool and answered from its own knowledge. It was right
this time. It would not always be.

The cause was my own tool. `calculate` rejected anything outside
`0-9 + - * / ( ) %` and *threw an exception* on `sqrt(2)`. The exception became an
`internal_error` span, the model got an opaque failure, and it did what models do:
guessed another syntax, failed again, then abandoned the tool.

The failed tool spans were 20 ms each. The retry storm they caused was 27 seconds.

<!-- Screenshot: AI Spans view of the failing trace, showing the two red internal_error tool spans -->

### 3. How I fixed it

Two changes, both in the tool:

```csharp
// 1. Understand the syntax models actually emit
expression = Regex.Replace(expression, @"sqrt\(\s*([0-9.]+)\s*\)", m => Math.Sqrt(...));
expression = Regex.Replace(expression, @"([0-9.]+)\s*(?:\*\*|\^)\s*([0-9.]+)", m => Math.Pow(...));

// 2. Never throw at a model - return something it can act on
try
{
    var value = new DataTable().Compute(expression, null);
    return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "0";
}
catch (Exception ex)
{
    return $"error: {ex.Message}. Use plain arithmetic, e.g. (2+3)*4 or sqrt(2).";
}
```

The same prompt, re-traced:

| | Before | After |
|---|---|---|
| Model round-trips | 4 | **2** |
| Tool spans | 3 (all `internal_error`) | **1 (ok)** |
| Input tokens | 2,488 | **1,134** |
| Output tokens | 352 | **90** |
| Latency | 27.3 s | **8.8 s** |

Same prompt, same model, one run each. Median over repeated runs: ~66% fewer
input tokens and roughly 3× faster.

The general lesson is the one I'd underline for anyone building tool-using agents:
**a tool that throws is a tool that teaches the model nothing.** An exception costs
you a span, a retry, a full re-send of the conversation, and eventually a worse
answer. A string the model can read costs you one round-trip.

<!-- Screenshot: same query, after the fix - one tool span, status ok -->

## Traces and Screenshots

The app it runs in — chat with the tool calls it actually made, the local corpus,
and the privacy center that records every cloud request:

| | |
|---|---|
| ![Chat with tool chips](media/app-10-chat-tools.png) | ![Indexed documents](media/app-09-documents.png) |
| ![Privacy center](media/app-05-privacy-log.png) | ![Memory](media/app-06-memory.png) |

Sentry (upload these to dev.to before publishing):

<!--
1. Explore > Traces, filtered to transaction:gen_ai.invoke_agent
2. AI Spans view of the failing sqrt trace (two internal_error tool spans)
3. AI Spans view after the fix (single ok tool span)
4. AI Agents > Models (latency/token comparison, cloud vs local)
5. AI Agents > Tools (calculate error rate before vs after)
-->

All numbers above come from those traces. Every run is a real `gen_ai.invoke_agent`
transaction with `gen_ai.chat` and `gen_ai.execute_tool` children.

## Bonus

**Broken tool calls, found.** The three `internal_error` spans above are the whole
reason I found the sqrt bug. I would not have noticed it from the terminal — the
agent answered correctly in the end, so the output looked fine. Only the trace
showed there were four round-trips and an abandoned tool behind it.

**Wasted tokens, quantified.** Each retry re-sends the whole conversation:

```
536  ->  593  ->  652  ->  707   input tokens
```

That's 2,488 tokens to reach an answer that needed 1,134. Every failing tool call
compounds: it costs a span, a retry, and a full re-send. Over a month of real use,
one throwing tool would quietly double your spend.

**Conversations: a real gap.** The .NET SDK does not emit
`gen_ai.conversation.id` — I checked the assembly, and the string isn't in
`Sentry.Extensions.AI` 7.1.0. So multi-turn sessions can't be grouped in the
Conversations view yet. I tagged `nova.conversation_id` on the scope as a
workaround, and it filters fine in Explore, but it won't populate Conversations
until the SDK sets that attribute. If you're on Python or Node, you likely don't
have this problem.

**What I'd do next:** wire `gen_ai.conversation.id` manually onto the ambient span
so multi-turn NOVA sessions replay properly, and add a tool-error-rate alert — the
sqrt bug would have been caught by "calculate error rate > 5%" on day one.

---

*Built for the [Sentry Agent Tracing Challenge](https://dev.to/challenges/sentry-2026-12-02).
Source: [naheel0/nova-agent](https://github.com/naheel0/nova-agent).*
