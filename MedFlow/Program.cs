using System.ComponentModel;
using System.Net;
using System.Text;
using System.Text.Json.Serialization;
using MedFlow.Application;
using MedFlow.Application.Common;
using MedFlow.Application.Common.Permissions;
using MedFlow.Auth;
using MedFlow.BackgroundServices;
using MedFlow.DataLayer.Repository;
using MedFlow.Infrastructure;
using MedFlow.Middleware;
using MedFlow.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Minio;
using Serilog;

TypeDescriptor.AddAttributes(typeof(DateOnly), new TypeConverterAttribute(typeof(DateOnlyTypeConverter)));

var builder = WebApplication.CreateBuilder(args);

// Loglar: konsol + logs/ papkasida kunlik fayl (sozlamalar appsettings.json -> "Serilog" bo'limida).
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
builder.Services.AddHostedService<MissedSessionSweepService>();
builder.Services.AddHostedService<ReminderBackgroundService>();
builder.Services.AddMedFlowRateLimiting();

// nginx/proksi ortida haqiqiy mijoz IP'si X-Forwarded-For'dan olinadi - aks holda rate limit
// hamma uchun bitta (127.0.0.1) bo'lib qoladi. Proksi shu serverda (loopback) deb hisoblanadi.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownProxies.Add(IPAddress.Loopback);
    options.KnownProxies.Add(IPAddress.IPv6Loopback);
});

var jwtSigningKey = builder.Configuration["Jwt:SigningKey"]
    ?? throw new InvalidOperationException("Jwt:SigningKey topilmadi.");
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
    });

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
// Har so'rov bitta qatorda (yo'l, status, davomiyligi)
app.UseSerilogRequestLogging();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseMiddleware<ExceptionHandlingMiddleware>();

// Development'da frontend http://localhost:5000 ga murojaat qiladi. Yo'naltirish
// bo'lsa, so'rov https://localhost:7270 ga ketadi va brauzer CORS preflight'ni
// rad etadi. Shuning uchun HTTPS'ga yo'naltirish faqat production'da yoqiladi.
if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.UseCors(FrontendCorsPolicy);

app.UseAuthentication();
app.UseAuthorization();

app.UseRateLimiter();

app.MapControllers();

app.Run();
