namespace MedFlow.Application.Common.Interfaces;

/// <summary>
/// Retsept fayllarini saqlash abstraksiyasi. Bazada faqat fayl kaliti (storage key) saqlanadi;
/// faylni ochish uchun har safar qisqa muddatli havola (presigned URL) yaratiladi, shuning uchun
/// bucket ochiq (public-read) bo'lishi shart emas.
/// </summary>
public interface IFileStorageService
{
    Task<string> SaveAsync(Stream content, string fileName, string contentType, CancellationToken ct = default);

    /// <summary>Faylni ochish uchun vaqtinchalik havola. Muddati sozlamadan olinadi (standart 15 daqiqa).</summary>
    Task<string> GetDownloadUrlAsync(string storageKey, CancellationToken ct = default);

    /// <summary>
    /// Faylni o'qish (API orqali, egalik tekshiruvidan keyin uzatish uchun). Topilmasa - null.
    /// Bron retseptlari shu yo'l bilan beriladi: anonim forma orqali kelgani uchun havola ochiq tarqatilmaydi.
    /// </summary>
    Task<StoredFile?> OpenReadAsync(string storageKey, CancellationToken ct = default);

    /// <summary>Faylni o'chiradi (yo'q bo'lsa - xato emas).</summary>
    Task DeleteAsync(string storageKey, CancellationToken ct = default);
}

/// <summary>Xotiradan o'qilgan fayl: mazmuni va turi.</summary>
public sealed record StoredFile(Stream Content, string ContentType);
