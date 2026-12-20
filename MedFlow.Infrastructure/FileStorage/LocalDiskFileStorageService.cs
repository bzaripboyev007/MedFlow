using MedFlow.Application.Common.Interfaces;
using Microsoft.Extensions.Configuration;

namespace MedFlow.Infrastructure.FileStorage;

/// <summary>
/// Dev-uchun mahalliy diskka yozadigan implementatsiya. Production'da shu interfeys
/// orqasida MinIO + presigned URL bilan almashtiriladi (spec bo'lim 5a/7).
/// </summary>
public class LocalDiskFileStorageService : IFileStorageService
{
    private readonly string _rootPath;
    private readonly string _publicBasePath;

    public LocalDiskFileStorageService(IConfiguration configuration)
    {
        // Nisbiy yo'l loyiha papkasiga nisbatan (bin/ emas - qayta build'da fayllar yo'qolmasin)
        _rootPath = Path.GetFullPath(configuration["FileStorage:RootPath"] ?? "uploads");
        _publicBasePath = configuration["FileStorage:PublicBasePath"] ?? "/uploads";
        Directory.CreateDirectory(_rootPath);
    }

    public async Task<string> SaveAsync(Stream content, string fileName, string contentType, CancellationToken ct = default)
    {
        var extension = Path.GetExtension(fileName);
        var storageKey = $"{Guid.NewGuid():N}{extension}";
        var fullPath = Path.Combine(_rootPath, storageKey);

        await using var fileStream = File.Create(fullPath);
        await content.CopyToAsync(fileStream, ct);

        return storageKey;
    }

    /// <summary>Faqat dev uchun: mahalliy diskda vaqtinchalik havola tushunchasi yo'q, oddiy yo'l qaytariladi.</summary>
    public Task<string> GetDownloadUrlAsync(string storageKey, CancellationToken ct = default)
        => Task.FromResult($"{_publicBasePath.TrimEnd('/')}/{storageKey}");

    public Task DeleteAsync(string storageKey, CancellationToken ct = default)
    {
        var safeKey = Path.GetFileName(storageKey ?? string.Empty);
        var fullPath = Path.Combine(_rootPath, safeKey);
        if (!string.IsNullOrEmpty(safeKey) && File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }

        return Task.CompletedTask;
    }

    public Task<StoredFile?> OpenReadAsync(string storageKey, CancellationToken ct = default)
    {
        // Faqat fayl nomi - "../" bilan papkadan chiqib ketishning oldi olinadi
        var safeKey = Path.GetFileName(storageKey ?? string.Empty);
        var fullPath = Path.Combine(_rootPath, safeKey);
        if (string.IsNullOrEmpty(safeKey) || !File.Exists(fullPath))
        {
            return Task.FromResult<StoredFile?>(null);
        }

        Stream stream = File.OpenRead(fullPath);
        return Task.FromResult<StoredFile?>(new StoredFile(stream, FileContentTypes.FromKey(safeKey)));
    }
}
