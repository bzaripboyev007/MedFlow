using MedFlow.Application.Common.Interfaces;
using MedFlow.Infrastructure.Auth;
using MedFlow.Infrastructure.FileStorage;
using MedFlow.Infrastructure.Notifications;
using MedFlow.Infrastructure.Telegram;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace MedFlow.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // "FileStorage:Provider": "Minio" (standart) yoki "Local" - MinIO ishga tushirilmagan dev muhit uchun
        if (string.Equals(configuration["FileStorage:Provider"], "Local", StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<IFileStorageService, LocalDiskFileStorageService>();
        }
        else
        {
            services.AddSingleton<IFileStorageService, MinioFileStorageService>();
        }
        // Scoped: IUnitOfWork orqali telefon -> Telegram chat topiladi
        services.AddScoped<INotificationSender, TelegramNotificationSender>();
        services.AddHttpClient<ITelegramOtpSender, TelegramOtpSender>();
        services.AddHttpClient(nameof(TelegramBotPollingService));
        services.AddHostedService<TelegramBotPollingService>();
        services.AddSingleton<IPasswordHasher, BCryptPasswordHasher>();
        services.AddSingleton<IJwtTokenService, JwtTokenService>();

        return services;
    }
}
