using MedFlow.Application.Common.Interfaces;
using MedFlow.DataLayer.Repository.Persistence;
using MedFlow.DataLayer.Repository.Persistence.Interceptors;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MedFlow.DataLayer.Repository;

public static class DependencyInjection
{
    public static IServiceCollection AddDataLayerRepository(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("ConnectionStrings:Default topilmadi.");

        // Audit: ICurrentUser API qatlamida ro'yxatdan o'tadi (HttpContext'dan UserId)
        services.AddScoped<AuditInterceptor>();
        services.AddScoped<AuthCacheInvalidationInterceptor>();
        services.AddDbContext<MedFlowDbContext>((sp, options) => options
            .UseNpgsql(connectionString)
            .AddInterceptors(
                sp.GetRequiredService<AuditInterceptor>(),
                sp.GetRequiredService<AuthCacheInvalidationInterceptor>()));

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IIdempotencyStore, IdempotencyStore>();
        services.AddSingleton<IDistributedLock>(new PostgresDistributedLock(connectionString));

        return services;
    }
}
