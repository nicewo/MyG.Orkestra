using System.ClientModel;
using System.ClientModel.Primitives;
using System.Runtime.CompilerServices;
using Anthropic;
using Microsoft.Extensions.AI;
using MyG.Orkestra.Core;
using OpenAI;

namespace MyG.Orkestra.Providers.Api;

/// <summary>
/// API anahtarıyla (token başına ücretli) çalışan sağlayıcı. Microsoft.Extensions.AI'nin
/// ortak IChatClient arayüzü kullanılır; Claude için resmi Anthropic SDK, GPT için OpenAI SDK,
/// Gemini için yine OpenAI SDK (Google'ın OpenAI uyumlu adresi).
/// </summary>
public sealed class ChatClientProvider : IOrkProvider
{
    // https://ai.google.dev/gemini-api/docs/openai (Google bu uyumluluğu beta sayıyor).
    private const string GeminiEndpoint = "https://generativelanguage.googleapis.com/v1beta/openai/";

    private readonly Func<IChatClient> _factory;
    private readonly string? _apiKey;

    /// <param name="httpClient">Yalnız testler için: OpenAI SDK isteklerini (GPT, Gemini) bu istemciden geçirir.</param>
    public ChatClientProvider(string id, string model, string? apiKey, HttpClient? httpClient = null)
    {
        Id = id;
        ModelLabel = model;
        _apiKey = apiKey;
        _factory = id == ProviderIds.Claude
            ? () => new AnthropicClient { ApiKey = apiKey! }.AsIChatClient(model)
            : () => CreateOpenAiClient(id, apiKey!, httpClient).GetChatClient(model).AsIChatClient();
    }

    private static OpenAIClient CreateOpenAiClient(string id, string apiKey, HttpClient? httpClient)
    {
        var options = new OpenAIClientOptions();
        if (id == ProviderIds.Gemini)
            options.Endpoint = new Uri(GeminiEndpoint);
        if (httpClient is not null)
            options.Transport = new HttpClientPipelineTransport(httpClient);
        return new OpenAIClient(new ApiKeyCredential(apiKey), options);
    }

    /// <summary>Hata metninde anahtar görünmesin.</summary>
    internal string Redact(string text) =>
        string.IsNullOrWhiteSpace(_apiKey) ? text : text.Replace(_apiKey, "***");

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

        // Gemini'ye sınır gönderilmez: belgede alan geçmiyor, düşünme token'ları sınırı yiyip cevabı boş bırakabilir.
        var isGemini = Id == ProviderIds.Gemini;
        var options = new ChatOptions { MaxOutputTokens = isGemini ? null : 8192 };
        var hasText = false;
        yield return ProviderEvent.ModelName(ModelLabel);

        await foreach (var update in client.GetStreamingResponseAsync(messages, options, cancellationToken))
        {
            if (!string.IsNullOrEmpty(update.Text))
            {
                hasText = true;
                yield return ProviderEvent.Delta(update.Text);
            }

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

        if (isGemini && !hasText)
            yield return ProviderEvent.Error("Gemini boş yanıt döndürdü.");
    }
}
