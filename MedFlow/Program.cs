using System.ComponentModel;
using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json.Serialization;
using MedFlow.Application;
using MedFlow.Application.Common;
using MedFlow.Application.Common.Permissions;
using MedFlow.Auth;
using MedFlow.BackgroundServices;
using MedFlow.DataLayer.Repository;
using MedFlow.DataLayer.Repository.Persistence;
using MedFlow.Domain.Entities;
using MedFlow.Health;
using MedFlow.Infrastructure.Auth;
using MedFlow.Infrastructure;
using MedFlow.Middleware;
using MedFlow.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Minio;
using Serilog;

TypeDescriptor.AddAttributes(typeof(DateOnly), new TypeConverterAttribute(typeof(DateOnlyTypeConverter)));

var builder = WebApplication.CreateBuilder(args);

// Loglar: faqat konsol, faylga yozilmaydi (sozlamalar appsettings.json -> "Serilog" bo'limida).
builder.Host.UseSerilog((context, services, logger) => logger
    .ReadFrom.Configuration(context.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext());

// Add services to the container.
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        options.JsonSerializerOptions.Converters.Add(new DateOnlyJsonConverter());
        options.JsonSerializerOptions.Converters.Add(new DateJsonConverter());
    });

// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "Bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "JWT access token: Bearer {token}"
    });
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } },
            Array.Empty<string>()
        }
    });
});

const string FrontendCorsPolicy = "FrontendCors";
builder.Services.AddCors(options =>
{
    options.AddPolicy(FrontendCorsPolicy, policy =>
    {
        if (builder.Environment.IsDevelopment())
        {
            // Vite band port bo'lsa keyingisini oladi (5173 → 5174 → 5175 ...),
            // shuning uchun development'da istalgan localhost portiga ruxsat beramiz.
            policy.SetIsOriginAllowed(origin =>
                Uri.TryCreate(origin, UriKind.Absolute, out var uri) && uri.IsLoopback);
        }
        else
        {
            policy.WithOrigins(
                builder.Configuration.GetSection("Cors:Origins").Get<string[]>()
                ?? new[] { "http://localhost:5173" });
        }

        policy.AllowAnyHeader()
            .AllowAnyMethod();
    });
});

var minioConfig = builder.Configuration.GetSection("Minio");
builder.Services.AddMinio(client => client
    .WithEndpoint(minioConfig["Endpoint"])
    .WithCredentials(minioConfig["AccessKey"], minioConfig["SecretKey"])
    .WithSSL(bool.Parse(minioConfig["UseSSL"]!))
    .Build());

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<MedFlow.Application.Common.Interfaces.ICurrentUser, HttpCurrentUser>();
builder.Services.AddDataLayerRepository(builder.Configuration);
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddApplication();
// Narxlar uchun yagona manba (yo'l haqi, standart tashrif narxi)
builder.Services.Configure<PricingOptions>(builder.Configuration.GetSection(PricingOptions.SectionName));
builder.Services.Configure<TelegramOptions>(builder.Configuration.GetSection(TelegramOptions.SectionName));
builder.Services.AddHostedService<MissedSessionSweepService>();
builder.Services.AddHostedService<ReminderBackgroundService>();
builder.Services.AddHostedService<MaintenanceBackgroundService>();
builder.Services.AddHostedService<NurseConfirmSweepService>();
builder.Services.AddMedFlowRateLimiting();
builder.Services.AddMedFlowHealthChecks();

// nginx/proksi ortida haqiqiy mijoz IP'si X-Forwarded-For'dan olinadi - aks holda rate limit
// hamma uchun bitta (127.0.0.1) bo'lib qoladi. Proksi shu serverda (loopback) deb hisoblanadi.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownProxies.Add(IPAddress.Loopback);
    options.KnownProxies.Add(IPAddress.IPv6Loopback);
    // nginx boshqa serverda yoki Docker tarmog'ida bo'lsa uning manzili sozlamada beriladi
    // ("ForwardedHeaders:KnownProxies": ["10.0.0.5"]). Aks holda hamma foydalanuvchi proksi IP si bilan
    // ko'rinib, IP bo'yicha so'rov limiti butun saytga umumiy bo'lib qolardi.
    foreach (var proxy in builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? Array.Empty<string>())
    {
        if (IPAddress.TryParse(proxy, out var address))
        {
            options.KnownProxies.Add(address);
        }
    }
});

var jwtSigningKey = builder.Configuration["Jwt:SigningKey"]
    ?? throw new InvalidOperationException("Jwt:SigningKey topilmadi.");
// HS256 kamida 256 bit (32 bayt) kalit talab qiladi. Qisqa kalit bilan ilova ishga tushib, birinchi
// login'da xato berardi - endi muammo darhol, ishga tushishda ko'rinadi.
if (Encoding.UTF8.GetByteCount(jwtSigningKey) < 32)
{
    throw new InvalidOperationException("Jwt:SigningKey kamida 32 bayt (32 ta lotin belgisi) bo'lishi kerak.");
}
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "MedFlow";

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtIssuer,
            ValidateAudience = true,
            ValidAudience = jwtIssuer,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSigningKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };

        // Muddati tugamagan token ham rad etiladi, agar parol almashgan, hisob o'chirilgan yoki
        // hamshira ishdan bo'shatilgan bo'lsa (SecurityStamp mos kelmaydi).
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var userIdValue = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                if (!long.TryParse(userIdValue, out var userId))
                {
                    context.Fail("Token yaroqsiz.");
                    return;
                }

                // 30 soniyalik kesh: har bir so'rovda bazaga bormaslik uchun. Parol/sessiya/hamshira faolligi
                // o'zgarsa kesh darhol tozalanadi (AuthCacheInvalidationInterceptor).
                if (!AuthStampCache.TryGet(userId, out var stamp, out var nurseActive))
                {
                    var db = context.HttpContext.RequestServices.GetRequiredService<MedFlowDbContext>();
                    var user = await db.Set<User>()
                        .AsNoTracking()
                        .Where(u => u.Id == userId)
                        .Select(u => new { u.SecurityStamp, NurseActive = u.LinkedNurse == null || u.LinkedNurse.IsActive })
                        .FirstOrDefaultAsync(context.HttpContext.RequestAborted);
                    if (user is null)
                    {
                        context.Fail("Sessiya yopilgan.");
                        return;
                    }

                    stamp = user.SecurityStamp;
                    nurseActive = user.NurseActive;
                    AuthStampCache.Set(userId, stamp, nurseActive);
                }

                var tokenStamp = context.Principal?.FindFirstValue(JwtTokenService.SecurityStampClaim);
                if (!nurseActive || !string.Equals(stamp, tokenStamp, StringComparison.Ordinal))
                {
                    context.Fail("Sessiya yopilgan.");
                    return;
                }

                // Admin panelidagi "Onlayn" belgisi uchun
                if (int.TryParse(context.Principal?.FindFirstValue("linkedNurseId"), out var nurseId))
                {
                    NursePresence.Touch(nurseId);
                }
            }
        };
    });

builder.Services.AddMemoryCache();
builder.Services.AddSingleton<LoginThrottle>();

builder.Services.AddAuthorization(options =>
{
    // Standart bo'yicha har bir endpoint autentifikatsiyani talab qiladi;
    // ochiq endpoint'lar (AuthController) [AllowAnonymous] bilan belgilanadi.
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();

    foreach (var code in PermissionCode.All)
    {
        options.AddPolicy(code, policy => policy.RequireAssertion(ctx => RolePermissions.Has(ctx.User, code)));
    }
});

var app = builder.Build();

app.UseForwardedHeaders();
// Har so'rovga CorrelationId (javob sarlavhasi X-Correlation-ID va barcha loglarda)
app.UseMiddleware<CorrelationIdMiddleware>();
// Har so'rov bitta qatorda (yo'l, status, davomiyligi). Health so'rovlari loglarni to'ldirmasin.
app.UseSerilogRequestLogging(options =>
{
    options.GetLevel = (ctx, _, ex) =>
        ex is null && ctx.Request.Path.StartsWithSegments("/health") ? Serilog.Events.LogEventLevel.Verbose
        : ex is not null || ctx.Response.StatusCode >= 500 ? Serilog.Events.LogEventLevel.Error
        : Serilog.Events.LogEventLevel.Information;
    options.EnrichDiagnosticContext = (diagnostic, ctx) =>
        diagnostic.Set("UserId", ctx.User.FindFirstValue(ClaimTypes.NameIdentifier));
});

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// CORS birinchi: aks holda 500 xato javoblarida CORS sarlavhasi bo'lmay, brauzer haqiqiy xatoni ko'rsatmasdi.
app.UseCors(FrontendCorsPolicy);

app.UseMiddleware<ExceptionHandlingMiddleware>();

// Development'da frontend http://localhost:5000 ga murojaat qiladi. Yo'naltirish
// bo'lsa, so'rov https://localhost:7270 ga ketadi va brauzer CORS preflight'ni
// rad etadi. Shuning uchun HTTPS'ga yo'naltirish faqat production'da yoqiladi.
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseAuthentication();
app.Use((context, next) => CorrelationIdMiddleware.PushUserIdAsync(context, next));
app.UseAuthorization();

app.UseRateLimiter();

app.MapControllers();
app.MapMedFlowHealthChecks();

app.Run();
