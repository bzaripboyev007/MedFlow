#nullable enable
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using Microsoft.Extensions.Options;

namespace MedFlow.Infrastructure.MedicineQa;

/// <summary>
/// OpenAI formatidagi API: /chat/completions va /embeddings. Ollama (o'z kompyuteringizda, bepul) va shu formatni
/// qo'llaydigan boshqa provayderlar bilan ishlaydi - faqat sozlama almashadi.
/// </summary>
public sealed class OpenAiCompatibleModel : IAiModel
{
    private readonly HttpClient _http;
    private readonly MedicineQaOptions _options;

    public OpenAiCompatibleModel(HttpClient http, IOptions<MedicineQaOptions> options)
    {
        _options = options.Value;
        _http = http;
        _http.Timeout = TimeSpan.FromSeconds(_options.TimeoutSeconds);
        if (!string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey);
        }
    }

    public async Task<string> CompleteJsonAsync(string systemPrompt, string userPrompt, CancellationToken ct = default)
    {
        var response = await PostAsync<ChatResponse>("chat/completions", new
        {
            model = _options.ChatModel,
            temperature = 0, // bir xil savolga bir xil javob - evals solishtirsa bo'ladi
            response_format = new { type = "json_object" },
            messages = new[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = userPrompt }
            }
        }, ct);
        return response.Choices?.FirstOrDefault()?.Message?.Content ?? throw new AiModelException("Model bo'sh javob qaytardi.");
    }

    public async Task<float[][]> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct = default)
    {
        var response = await PostAsync<EmbeddingResponse>("embeddings", new { model = _options.EmbeddingModel, input = texts }, ct);
        if (response.Data?.Count != texts.Count)
        {
            throw new AiModelException("Embedding soni so'rovga mos emas.");
        }

        return response.Data.OrderBy(d => d.Index).Select(d => d.Embedding).ToArray();
    }

    private async Task<T> PostAsync<T>(string path, object body, CancellationToken ct)
    {
        try
        {
            // StringContent uzunligi oldindan ma'lum (Content-Length) - ayrim lokal serverlar "chunked" so'rovni yoqtirmaydi
            using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            using var response = await _http.PostAsync($"{_options.BaseUrl.TrimEnd('/')}/{path}", content, ct);
            if (!response.IsSuccessStatusCode)
            {
                throw new AiModelException($"{path}: HTTP {(int)response.StatusCode}");
            }

            return await response.Content.ReadFromJsonAsync<T>(cancellationToken: ct) ?? throw new AiModelException($"{path}: bo'sh javob");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or UriFormatException or InvalidOperationException
                                   || (ex is OperationCanceledException && !ct.IsCancellationRequested)) // vaqt tugadi
        {
            throw new AiModelException($"{path}: {ex.GetType().Name}", ex);
        }
    }

    private sealed record ChatResponse([property: JsonPropertyName("choices")] List<Choice>? Choices);
    private sealed record Choice([property: JsonPropertyName("message")] Message? Message);
    private sealed record Message([property: JsonPropertyName("content")] string? Content);
    private sealed record EmbeddingResponse([property: JsonPropertyName("data")] List<EmbeddingItem>? Data);
    private sealed record EmbeddingItem([property: JsonPropertyName("index")] int Index, [property: JsonPropertyName("embedding")] float[] Embedding);
}
