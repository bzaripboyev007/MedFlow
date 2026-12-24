#nullable enable
namespace MedFlow.Application.Common.Interfaces;

/// <summary>
/// AI modeli abstraksiyasi. Boshqa provayderga o'tish uchun shu interfeysning yangi amalga oshirilishi
/// yoziladi va Infrastructure/DependencyInjection.cs da almashtiriladi - qolgan kod o'zgarmaydi.
/// </summary>
public interface IAiModel
{
    /// <summary>Modeldan bitta JSON obyekt so'raydi va javob matnini qaytaradi.</summary>
    Task<string> CompleteJsonAsync(string systemPrompt, string userPrompt, CancellationToken ct = default);

    /// <summary>Har matn uchun bitta vektor (tartibi saqlanadi).</summary>
    Task<float[][]> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct = default);
}

/// <summary>Model javob bermadi yoki tushunarsiz javob qaytardi.</summary>
public sealed class AiModelException : Exception
{
    public AiModelException(string message, Exception? inner = null) : base(message, inner) { }
}
