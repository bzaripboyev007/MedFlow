#nullable enable
namespace MedFlow.Application.Common;

/// <summary>
/// "MedicineQa" bo'limi. Standart holatda o'chiq. Enabled=true, model sozlanmagan bo'lsa - AI'siz rejim:
/// yo'riqnomaning mos bo'limlari ko'rsatiladi. ApiKey faqat user-secrets yoki muhit o'zgaruvchisida saqlanadi.
/// </summary>
public class MedicineQaOptions
{
    public const string SectionName = "MedicineQa";

    public bool Enabled { get; set; }

    /// <summary>OpenAI'ga mos API manzili. Ollama: http://localhost:11434/v1</summary>
    public string BaseUrl { get; set; } = "";
    public string ApiKey { get; set; } = "";

    /// <summary>Javob yozadigan model. Bo'sh bo'lsa - AI'siz rejim.</summary>
    public string ChatModel { get; set; } = "";

    /// <summary>Matnni vektorga aylantiradigan model. Bo'sh bo'lsa - faqat kalit so'z qidiruvi.</summary>
    public string EmbeddingModel { get; set; } = "";

    /// <summary>Modelga beriladigan yo'riqnoma bo'laklari soni.</summary>
    public int PassageCount { get; set; } = 5;

    public int TimeoutSeconds { get; set; } = 120;

    public bool HasChatModel => !string.IsNullOrWhiteSpace(BaseUrl) && !string.IsNullOrWhiteSpace(ChatModel);
    public bool HasEmbeddingModel => !string.IsNullOrWhiteSpace(BaseUrl) && !string.IsNullOrWhiteSpace(EmbeddingModel);
}
