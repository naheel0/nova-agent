using System.Text.Json;
using Microsoft.Extensions.AI;
using Nova.Core.Settings;
using Sentry;

#pragma warning disable SENTRY0001   // Sentry's .NET agent tracing is still experimental API

namespace Nova.Observability;

public sealed record TraceRecord(
    DateTimeOffset Timestamp,
    string Operation,
    string Provider,
    string Model,
    long DurationMs,
    int InputTokens,
    int OutputTokens,
    int ToolCalls,
    string Status,
    string? Error);

public static class SentryBootstrap
{
    public sealed record Result(bool Enabled, string Reason);

    private static bool _initialized;

    public static bool IsInitialized => _initialized;

    /// <summary>
    /// Sentry is opt-in. If this never runs, the SDK cannot open a socket — that is
    /// the enforcement point for NOVA's privacy guarantee, not a config flag.
    /// </summary>
    public static Result TryInit(NovaSettings settings, bool localOnlyMode)
    {
        if (localOnlyMode)
            return new Result(false, "local-only mode is on");
        if (!settings.TelemetryEnabled)
            return new Result(false, "telemetry is off");
        if (string.IsNullOrWhiteSpace(settings.SentryDsn))
            return new Result(false, "no DSN configured");

        if (_initialized) return new Result(true, "already initialised");

        SentrySdk.Init(o =>
        {
            o.Dsn = settings.SentryDsn;
            o.TracesSampleRate = 1.0;
            o.SendDefaultPii = false;
            o.Environment = "desktop";
            o.Release = "nova@0.2.0";

            // Never ship request bodies or identity, even if a library adds them.
            o.SetBeforeSend(e =>
            {
                e.Request = null!;
                e.User = null!;
                return e;
            });
        });

        _initialized = true;
        return new Result(true, "initialised");
    }

    /// <summary>Re-applies settings after a privacy toggle changed.</summary>
    public static Result Apply(NovaSettings settings)
    {
        Shutdown();
        return TryInit(settings, settings.LocalOnlyMode);
    }

    public static void Shutdown()
    {
        if (!_initialized) return;
        SentrySdk.Close();
        _initialized = false;
    }

    public static Task FlushAsync() =>
        _initialized ? SentrySdk.FlushAsync(TimeSpan.FromSeconds(3)) : Task.CompletedTask;
}

/// <summary>Wraps chat clients so model and tool calls become Sentry AI spans.</summary>
public static class AiTracing
{
    public static IChatClient Wrap(IChatClient inner, NovaSettings settings)
    {
        if (!SentryBootstrap.IsInitialized) return inner;

        return inner.AddSentry(o =>
        {
            o.Experimental.AgentName = "NOVA";
            // Privacy rule: metadata yes, content only with explicit opt-in.
            o.Experimental.RecordInputs = settings.CapturePromptContentInTelemetry;
            o.Experimental.RecordOutputs = settings.CapturePromptContentInTelemetry;
        });
    }

    /// <summary>Without this, tool spans never attach to the agent span.</summary>
    public static ChatOptions Instrument(ChatOptions options) =>
        SentryBootstrap.IsInitialized ? options.AddSentryToolInstrumentation() : options;
}

/// <summary>
/// Local observability: always on, never leaves the machine. This is the default
/// source of truth for the Privacy Center, independent of Sentry.
/// </summary>
public sealed class LocalTraceStore
{
    private readonly string _path;
    private readonly object _gate = new();
    private readonly Queue<TraceRecord> _recent = new();
    private const int MaxInMemory = 500;

    public LocalTraceStore(string? directory = null)
    {
        var dir = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NOVA", "logs");
        Directory.CreateDirectory(dir);
        _path = Path.Combine(dir, "traces.jsonl");
    }

    public void Record(TraceRecord record)
    {
        lock (_gate)
        {
            _recent.Enqueue(record);
            while (_recent.Count > MaxInMemory) _recent.Dequeue();

            try
            {
                File.AppendAllText(_path, JsonSerializer.Serialize(record) + Environment.NewLine);
            }
            catch (IOException)
            {
                // Logging must never break the agent.
            }
        }
    }

    public IReadOnlyList<TraceRecord> Recent(int count = 100)
    {
        lock (_gate)
        {
            if (_recent.Count == 0) LoadFromDisk();

            return _recent.Reverse().Take(count).ToList();
        }
    }

    /// <summary>
    /// Traces are on disk so the Privacy Center still shows history after a
    /// restart. Called once, lazily, on the first read.
    /// </summary>
    private void LoadFromDisk()
    {
        if (!File.Exists(_path)) return;

        try
        {
            foreach (var line in File.ReadLines(_path).TakeLast(MaxInMemory))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;

                var record = JsonSerializer.Deserialize<TraceRecord>(line);
                if (record is not null) _recent.Enqueue(record);
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            // A corrupt tail must not take the app down.
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _recent.Clear();
            try { File.Delete(_path); } catch (IOException) { }
        }
    }
}
