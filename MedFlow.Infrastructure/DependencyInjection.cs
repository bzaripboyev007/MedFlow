using MedFlow.Application.Common.Interfaces;
using MedFlow.Infrastructure.Auth;
using MedFlow.Infrastructure.FileStorage;
using MedFlow.Infrastructure.MedicineQa;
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
        // Fayllar faqat MinIO'da saqlanadi (dev'da: docker compose up -d)
        services.AddSingleton<IFileStorageService, MinioFileStorageService>();
        // Scoped: IUnitOfWork orqali telefon -> Telegram chat topiladi
        services.AddScoped<INotificationSender, TelegramNotificationSender>();
        services.AddHttpClient<ITelegramOtpSender, TelegramOtpSender>();
        services.AddHttpClient(nameof(TelegramBotPollingService));
        services.AddHostedService<TelegramBotPollingService>();
        services.AddSingleton<IPasswordHasher, BCryptPasswordHasher>();
        services.AddSingleton<IJwtTokenService, JwtTokenService>();
        services.AddSingleton<ILeafletSource, JsonLeafletSource>();
        services.AddHttpClient<IAiModel, OpenAiCompatibleModel>();

        return services;
    }
}
