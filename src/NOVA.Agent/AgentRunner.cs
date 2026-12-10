using System.Diagnostics;
using Microsoft.Extensions.AI;
using Sentry;

#pragma warning disable SENTRY0001

namespace Nova.Agent;

public sealed class AgentRunner(Config cfg, Storage store)
{
    private const string SystemPrompt =
        """
        You are NOVA, a privacy-first personal assistant running on the user's machine.
        Use the available tools when they help answer the request. Do the work, then answer
        in one or two short sentences. Never invent tool output.
        """;

    public async Task<int> RunAsync(string prompt, string conversationId)
    {
        var messages = new List<ChatMessage>
        {
            new(ChatRole.System, SystemPrompt),
            new(ChatRole.User, prompt),
        };

        store.AppendMessage(conversationId, "user", prompt);

        // AddSentry() opens its own gen_ai.invoke_agent transaction, so we tag the
        // ambient scope instead of starting a second trace (which shows up as an
        // orphan next to the real one).
        SentrySdk.ConfigureScope(scope =>
        {
            scope.SetTag("nova.provider", cfg.Provider);
            scope.SetTag("nova.model", cfg.Model);
            scope.SetTag("nova.conversation_id", conversationId);
        });

        var chat = ChatClientFactory.Create(cfg, store);
        var options = new ChatOptions
        {
            ModelId = cfg.Model,
            Tools = NovaTools.Create(store),
        }.AddSentryToolInstrumentation();   // without this, tool spans are invisible

        var sw = Stopwatch.StartNew();
        try
        {
            var response = await chat.GetResponseAsync(messages, options);
            var text = response.Text;

            store.AppendMessage(conversationId, "assistant", text);

            sw.Stop();
            Console.WriteLine($"\nNOVA: {text}\n");
            Console.WriteLine($"  model      : {cfg.Provider}/{cfg.Model}");
            Console.WriteLine($"  latency    : {sw.ElapsedMilliseconds} ms");
            Console.WriteLine($"  tokens     : in {response.Usage?.InputTokenCount ?? 0} / out {response.Usage?.OutputTokenCount ?? 0}");
            Console.WriteLine($"  tools used : {(response.Messages.Any(m => m.Contents.OfType<FunctionCallContent>().Any()) ? "yes" : "none")}");
            Console.WriteLine($"  sentry     : {(SentrySetup.Initialized ? "trace sent" : "off (no consent / local-only)")}");

            return 0;
        }
        catch (Exception ex)
        {
            SentrySdk.CaptureException(ex);
            Console.Error.WriteLine($"[error] {ex.Message}");
            return 1;
        }
        finally
        {
            await SentrySdk.FlushAsync(TimeSpan.FromSeconds(5));
        }
    }
}
