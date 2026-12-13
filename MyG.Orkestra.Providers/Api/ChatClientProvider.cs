using System.Runtime.CompilerServices;
using Anthropic;
using Microsoft.Extensions.AI;
using MyG.Orkestra.Core;
using OpenAI;

namespace MyG.Orkestra.Providers.Api;

/// <summary>
/// API anahtarıyla (token başına ücretli) çalışan sağlayıcı. Microsoft.Extensions.AI'nin
/// ortak IChatClient arayüzü kullanılır; Claude için resmi Anthropic SDK, GPT için OpenAI SDK.
/// </summary>
public sealed class ChatClientProvider : IOrkProvider
{
    private readonly Func<IChatClient> _factory;
    private readonly string? _apiKey;

    public ChatClientProvider(string id, string model, string? apiKey)
    {
        Id = id;
        ModelLabel = model;
        _apiKey = apiKey;
        _factory = id == ProviderIds.Claude
            ? () => new AnthropicClient { ApiKey = apiKey! }.AsIChatClient(model)
            : () => new OpenAIClient(apiKey!).GetChatClient(model).AsIChatClient();
    }

    public string Id { get; }
    public string DisplayName => ProviderIds.DisplayName(Id);
    public string Backend => "API";
    public string ModelLabel { get; }

    public Task<ProviderStatus> CheckAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(string.IsNullOrWhiteSpace(_apiKey)
            ? new ProviderStatus(false, "API anahtarı yok")
            : new ProviderStatus(true, ModelLabel));

    public async IAsyncEnumerable<ProviderEvent> StreamAsync(ProviderRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_apiKey))
            throw new InvalidOperationException($"{DisplayName} API anahtarı kayıtlı değil. Ayarlar'dan ekle ya da abonelik (CLI) moduna geç.");

        using var client = _factory();
        var messages = new List<ChatMessage> { new(ChatRole.System, request.SystemPrompt) };
        messages.AddRange(request.History.Select(h =>
            new ChatMessage(h.Role == HistoryRole.User ? ChatRole.User : ChatRole.Assistant, h.Text)));

        var options = new ChatOptions { MaxOutputTokens = 8192 };
        yield return ProviderEvent.ModelName(ModelLabel);

        await foreach (var update in client.GetStreamingResponseAsync(messages, options, cancellationToken))
        {
            if (!string.IsNullOrEmpty(update.Text))
                yield return ProviderEvent.Delta(update.Text);

            foreach (var usage in update.Contents.OfType<UsageContent>())
            {
                yield return new ProviderEvent(ProviderEventKind.Usage)
                {
                    InputTokens = usage.Details.InputTokenCount,
                    OutputTokens = usage.Details.OutputTokenCount,
                    CachedTokens = usage.Details.CachedInputTokenCount
                };
            }
        }
    }
}
