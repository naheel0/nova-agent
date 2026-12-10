using Nova.Agent;
using Sentry;

var cfg = Config.FromEnvironment();

// Privacy gate first: if the user hasn't consented (or is in local-only mode),
// Sentry is never initialised and cannot send anything.
var (sentryOn, reason) = SentrySetup.TryInit(cfg);

Console.WriteLine("NOVA.Agent  (privacy-first agent core)");
Console.WriteLine($"  provider    : {cfg.Provider}");
Console.WriteLine($"  model       : {cfg.Model}");
Console.WriteLine($"  local-only  : {(cfg.LocalOnly ? "on" : "off")}");
Console.WriteLine($"  content in traces: {(cfg.RecordContent ? "on" : "off")}");
Console.WriteLine($"  sentry      : {(sentryOn ? "on" : $"off — {reason}")}");
Console.WriteLine();

using var store = new Storage();
var runner = new AgentRunner(cfg, store);

var prompt = args.Length > 0
    ? string.Join(' ', args)
    : "What is (17*23)+5, and what time is it right now?";

var conversationId = Guid.NewGuid().ToString("N");
var code = await runner.RunAsync(prompt, conversationId);

if (sentryOn)
    await SentrySdk.FlushAsync(TimeSpan.FromSeconds(10));

return code;
