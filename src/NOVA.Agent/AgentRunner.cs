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
        var chat = ChatClientFactory.Create(cfg, store);

        var options = new ChatOptions
        {
            ModelId = cfg.Model,
            Tools = NovaTools.Create(store),
            // Without this, function-call spans are invisible in Sentry.
        }.AddSentryToolInstrumentation();

        var messages = new List<ChatMessage>
        {
            new(ChatRole.System, SystemPrompt),
            new(ChatRole.User, prompt),
        };

        store.AppendMessage(conversationId, "user", prompt);

        var sw = Stopwatch.StartNew();
        var tx = SentrySdk.StartTransaction("agent.run", "ai.run");
        tx.SetTag("nova.provider", cfg.Provider);
        tx.SetTag("nova.model", cfg.Model);

        try
        {
            var response = await chat.GetResponseAsync(messages, options);
            var text = response.Text;

            store.AppendMessage(conversationId, "assistant", text);

            tx.SetData("gen_ai.usage.input_tokens", response.Usage?.InputTokenCount ?? 0);
            tx.SetData("gen_ai.usage.output_tokens", response.Usage?.OutputTokenCount ?? 0);

            sw.Stop();
            Console.WriteLine($"\nNOVA: {text}\n");
            Console.WriteLine($"  model      : {cfg.Provider}/{cfg.Model}");
            Console.WriteLine($"  latency    : {sw.ElapsedMilliseconds} ms");
            Console.WriteLine($"  tokens     : in {response.Usage?.InputTokenCount ?? 0} / out {response.Usage?.OutputTokenCount ?? 0}");
            Console.WriteLine($"  tools used : {(response.Messages.Any(m => m.Contents.OfType<FunctionCallContent>().Any()) ? "yes" : "none")}");
            Console.WriteLine($"  sentry     : {(SentrySetup.Initialized ? "trace sent" : "off (no consent / local-only)")}");

            tx.Finish();
            return 0;
        }
        catch (Exception ex)
        {
            tx.Finish(SpanStatus.InternalError);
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
