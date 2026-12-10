using Sentry;

namespace Nova.Agent;

/// <summary>
/// Sentry is opt-in and never initialised unless the user has consented AND
/// local-only mode is off. If we never call SentrySdk.Init, the SDK cannot
/// open a socket — that is the enforcement point for NOVA's privacy guarantee.
/// </summary>
public static class SentrySetup
{
    public static bool Initialized { get; private set; }

    public static (bool ok, string reason) TryInit(Config cfg)
    {
        if (cfg.LocalOnly)
            return (false, "local-only mode is on: telemetry disabled");
        if (!cfg.TelemetryConsent)
            return (false, "no telemetry consent (set NOVA_TELEMETRY_CONSENT=1)");
        if (string.IsNullOrWhiteSpace(cfg.Dsn))
            return (false, "SENTRY_DSN is not set");

        SentrySdk.Init(o =>
        {
            o.Dsn = cfg.Dsn;
            o.TracesSampleRate = 1.0;          // demo: capture every run
            o.SendDefaultPii = false;
            o.Environment = "demo";
            o.Release = "nova-agent@0.1.0";
            o.Debug = cfg.SentryDebug;

            // NOVA rule: never ship raw content in errors. AI spans are already
            // scrubbed by RecordInputs/RecordOutputs=false; this catches the rest.
            o.SetBeforeSend(e =>
            {
                e.Request = null!;
                e.User = null!;
                return e;
            });
        });

        Initialized = true;
        return (true, "initialised");
    }
}
