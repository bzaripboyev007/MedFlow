using Microsoft.Extensions.Hosting;
using MedFlow.Application.Common.Interfaces;
using Microsoft.Extensions.Configuration;
using Minio;
using Minio.DataModel.Args;

namespace MedFlow.Infrastructure.FileStorage;

/// <summary>
/// Retsept fayllarini MinIO (S3-mos) obyekt xotirasida saqlaydi. Bucket yopiq (private) bo'lishi kerak:
/// fayl faqat qisqa muddatli presigned URL orqali ochiladi, havola esa faqat ruxsati bor
/// foydalanuvchiga (API'dagi egalik tekshiruvidan keyin) beriladi.
/// </summary>
public class MinioFileStorageService : IFileStorageService
{
    private const int DefaultPresignedUrlExpirySeconds = 15 * 60;

    private readonly IMinioClient _client;
    private readonly string _bucketName;
    private readonly int _presignedUrlExpirySeconds;

    public MinioFileStorageService(IConfiguration configuration, IHostEnvironment environment)
    {
        var endpoint = configuration["Minio:Endpoint"] ?? "localhost:9000";
        // Standart "minioadmin" kalitlariga qaytilmaydi: kalit sozlanmagan bo'lsa ilova ishga tushmaydi.
        var accessKey = configuration["Minio:AccessKey"];
        var secretKey = configuration["Minio:SecretKey"];
        if (string.IsNullOrWhiteSpace(accessKey) || string.IsNullOrWhiteSpace(secretKey))
        {
            throw new InvalidOperationException("Minio:AccessKey / Minio:SecretKey sozlanmagan.");
        }

        // Lokal dev'da docker'dagi standart kalit qulay, lekin production'da bemor retseptlari ochiq qolardi.
        if (!environment.IsDevelopment() && (accessKey == "minioadmin" || secretKey == "minioadmin"))
        {
            throw new InvalidOperationException("Production'da MinIO standart (minioadmin) kaliti bilan ishlatilmaydi.");
        }
        var useSsl = bool.Parse(configuration["Minio:UseSsl"] ?? "false");
        _bucketName = configuration["Minio:BucketName"] ?? "medflow-prescriptions";

        // S3 presigned URL muddati 1 soniyadan 7 kungacha bo'lishi mumkin.
        _presignedUrlExpirySeconds = int.TryParse(configuration["Minio:PresignedUrlExpirySeconds"], out var seconds)
            ? Math.Clamp(seconds, 1, 7 * 24 * 60 * 60)
            : DefaultPresignedUrlExpirySeconds;

        _client = new MinioClient()
            .WithEndpoint(endpoint)
            .WithCredentials(accessKey, secretKey)
            .WithSSL(useSsl)
            .Build();
    }

    public async Task<string> SaveAsync(Stream content, string fileName, string contentType, CancellationToken ct = default)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        var storageKey = $"{Guid.NewGuid():N}{extension}";

        await _client.PutObjectAsync(new PutObjectArgs()
            .WithBucket(_bucketName)
            .WithObject(storageKey)
            .WithStreamData(content)
            .WithObjectSize(content.Length)
            .WithContentType(contentType), ct);

        return storageKey;
    }

    public Task<string> GetDownloadUrlAsync(string storageKey, CancellationToken ct = default)
    {
        return _client.PresignedGetObjectAsync(new PresignedGetObjectArgs()
            .WithBucket(_bucketName)
            .WithObject(storageKey)
            .WithExpiry(_presignedUrlExpirySeconds));
    }

    public Task DeleteAsync(string storageKey, CancellationToken ct = default)
        => _client.RemoveObjectAsync(new RemoveObjectArgs().WithBucket(_bucketName).WithObject(storageKey), ct);

    public async Task<StoredFile?> OpenReadAsync(string storageKey, CancellationToken ct = default)
    {
        var buffer = new MemoryStream();
        try
        {
            await _client.GetObjectAsync(new GetObjectArgs()
                .WithBucket(_bucketName)
                .WithObject(storageKey)
                .WithCallbackStream((stream, token) => stream.CopyToAsync(buffer, token)), ct);
        }
        catch (Minio.Exceptions.ObjectNotFoundException)
        {
            return null;
        }

        buffer.Position = 0;
        return new StoredFile(buffer, FileContentTypes.FromKey(storageKey));
    }
}
