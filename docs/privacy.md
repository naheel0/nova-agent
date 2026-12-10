# Privacy model

NOVA's default is: nothing leaves the machine. Observability is the one place
where that promise gets hard, because tracing is only useful if it leaves.

The rule we implemented:

1. **Sentry is off unless the user opts in.** No `SentryDsn` is read, and
   `SentrySdk.Init()` is not called, unless `NOVA_TELEMETRY_CONSENT=1`.
2. **Local-only mode overrides consent.** `NOVA_LOCAL_ONLY=1` disables cloud
   providers and telemetry.
3. **Metadata, not content.** Spans carry model name, timings, token counts and
   status. Prompt text, tool arguments and model responses are excluded via
   `Experimental.RecordInputs/RecordOutputs = false`.
4. **Errors are scrubbed** before send (`Request` and `User` set to null).

The trade-off is real and worth stating: with content off, Sentry tells you
*where* the agent got slow or broke, not *why* the model said something odd.
Content is a per-run opt-in (`NOVA_TELEMETRY_CONTENT=1`) for debugging sessions
on synthetic data.
