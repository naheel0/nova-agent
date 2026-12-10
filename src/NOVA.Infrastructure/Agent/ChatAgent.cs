using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.Extensions.AI;
using Nova.Core.Abstractions;
using Nova.Core.Models;
using Nova.Core.Settings;
using Nova.Infrastructure.Storage;
using Nova.Observability;

namespace Nova.Infrastructure.Agent;

public sealed class ChatAgent(
    IProviderFactory providers,
    IConversationStore conversations,
    IMemoryStore memories,
    IDocumentService documents,
    IPrivacyService privacy,
    IToolCatalog tools) : IChatAgent
{
    private sealed class Usage
    {
        public int Input;
        public int Output;
        public int ToolCalls;
    }

    public async IAsyncEnumerable<AgentEvent> RunAsync(
        AgentRequest request,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        if (ProviderKindGuard.IsCloud(request.Provider.ProviderType) && !privacy.IsCloudAllowed)
        {
            yield return new AgentEvent.Failed(
                "Cloud providers are disabled. Turn off local-only mode or grant consent in Settings → Privacy.");
            yield break;
        }

        IChatClient? client = null;
        string? startupError = null;
        try
        {
            client = providers.Create(request.Provider, request.Model, request.Settings);
        }
        catch (Exception ex)
        {
            startupError = ex.Message;
        }

        if (startupError is not null)
        {
            yield return new AgentEvent.Failed(startupError);
            yield break;
        }
        if (client is null) yield break;

        var history = await conversations.GetMessagesAsync(request.ConversationId, ct);
        var messages = await BuildMessagesAsync(request, history, ct);
        var options = BuildOptions(request);

        if (ProviderKindGuard.IsCloud(request.Provider.ProviderType))
        {
            await privacy.RecordAsync(new PrivacyEvent
            {
                EventType = PrivacyEventType.CloudRequest,
                Provider = request.Provider.Name,
                Model = request.Model,
                DataCategory = "prompt_and_history",
                ConsentStatus = "granted",
            }, ct);
        }

        var sw = Stopwatch.StartNew();
        var text = new StringBuilder();
        var usage = new Usage();

        // C# forbids `yield` inside try/catch, so drive the iterator manually and
        // translate failures at the call site.
        await using var inner = ExecuteAsync(client, messages, options, request.Settings.Streaming, text, usage, ct)
            .GetAsyncEnumerator(ct);

        while (true)
        {
            var moved = false;
            var cancelled = false;
            Exception? failure = null;

            try
            {
                moved = await inner.MoveNextAsync();
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                cancelled = true;
            }
            catch (Exception ex)
            {
                failure = ex;
            }

            if (cancelled) break;

            if (failure is not null)
            {
                await conversations.AddMessageAsync(new Message
                {
                    ConversationId = request.ConversationId,
                    Role = MessageRole.Assistant,
                    Content = text.ToString(),
                    ProviderId = request.Provider.Id,
                    ModelId = request.Model,
                    Status = "failed",
                }, CancellationToken.None);

                yield return new AgentEvent.Failed(failure.Message);
                break;
            }

            if (!moved) break;
            yield return inner.Current;
        }

        sw.Stop();

        await conversations.AddMessageAsync(new Message
        {
            ConversationId = request.ConversationId,
            Role = MessageRole.Assistant,
            Content = text.ToString(),
            ProviderId = request.Provider.Id,
            ModelId = request.Model,
            TokenCount = usage.Output,
            Status = "complete",
        }, ct);

        yield return new AgentEvent.Completed(
            text.ToString(),
            new AgentUsage(usage.Input, usage.Output, usage.ToolCalls, sw.Elapsed));
    }

    private ChatOptions BuildOptions(AgentRequest request) => AiTracing.Instrument(new ChatOptions
    {
        ModelId = request.Model,
        Temperature = (float)request.Settings.Temperature,
        TopP = (float)request.Settings.TopP,
        MaxOutputTokens = request.Settings.MaxOutputTokens,
        Tools = tools.CreateTools(request.ConversationId),
    });

    private async IAsyncEnumerable<AgentEvent> ExecuteAsync(
        IChatClient client,
        IList<ChatMessage> messages,
        ChatOptions options,
        bool streaming,
        StringBuilder text,
        Usage usage,
        [EnumeratorCancellation] CancellationToken ct)
    {
        if (streaming)
        {
            // Function calls are executed by the pipeline; pair each result with
            // the call that started it so the UI can clear its chip.
            var pendingCalls = new Queue<string>();

            await foreach (var update in client.GetStreamingResponseAsync(messages, options, ct))
            {
                foreach (var content in update.Contents)
                {
                    switch (content)
                    {
                        case TextContent t when !string.IsNullOrEmpty(t.Text):
                            text.Append(t.Text);
                            yield return new AgentEvent.Delta(t.Text);
                            break;
                        case FunctionCallContent call:
                            usage.ToolCalls++;
                            pendingCalls.Enqueue(call.Name);
                            yield return new AgentEvent.ToolStarted(call.Name);
                            break;
                        case FunctionResultContent:
                            yield return new AgentEvent.ToolFinished(
                                pendingCalls.Count > 0 ? pendingCalls.Dequeue() : "tool",
                                true);
                            break;
                        case UsageContent u:
                            usage.Input += (int)(u.Details.InputTokenCount ?? 0);
                            usage.Output += (int)(u.Details.OutputTokenCount ?? 0);
                            break;
                    }
                }
            }
        }
        else
        {
            var response = await client.GetResponseAsync(messages, options, ct);
            text.Append(response.Text);

            foreach (var m in response.Messages)
                foreach (var c in m.Contents)
                    if (c is FunctionCallContent call)
                    {
                        usage.ToolCalls++;
                        yield return new AgentEvent.ToolStarted(call.Name);
                    }

            usage.Input = (int)(response.Usage?.InputTokenCount ?? 0);
            usage.Output = (int)(response.Usage?.OutputTokenCount ?? 0);
            yield return new AgentEvent.Delta(response.Text);
        }
    }

    private async Task<List<ChatMessage>> BuildMessagesAsync(
        AgentRequest request,
        IReadOnlyList<Message> history,
        CancellationToken ct)
    {
        var cfg = request.Settings;
        var messages = new List<ChatMessage> { new(ChatRole.System, cfg.SystemPrompt) };

        if (cfg.MemoryEnabled)
        {
            var memory = await memories.GetAsync(onlyEnabled: true, ct);
            if (memory.Count > 0)
            {
                var block = string.Join("\n", memory.Take(25).Select(m => $"- {m.Content}"));
                messages.Add(new ChatMessage(ChatRole.System, $"Long-term memory about the user:\n{block}"));
            }
        }

        // Ground answers in the user's own indexed documents when any exist.
        var context = await documents.RetrieveAsync(request.Prompt, 3, ct);
        if (context.Count > 0)
        {
            var block = string.Join("\n---\n", context.Select(c => $"[{c.DocumentName}] {c.Chunk.Text}"));
            messages.Add(new ChatMessage(ChatRole.System,
                $"Relevant excerpts from the user's local documents. Use them if they help:\n{block}"));
        }

        foreach (var m in history)
        {
            messages.Add(new ChatMessage(
                m.Role switch
                {
                    MessageRole.Assistant => ChatRole.Assistant,
                    MessageRole.System => ChatRole.System,
                    _ => ChatRole.User,
                },
                m.Content));
        }

        messages.Add(new ChatMessage(ChatRole.User, request.Prompt));
        return messages;
    }
}

internal static class ProviderKindGuard
{
    public static bool IsCloud(string providerType) =>
        !string.Equals(providerType, ProviderKind.Ollama, StringComparison.OrdinalIgnoreCase);
}
