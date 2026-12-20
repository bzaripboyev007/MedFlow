using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Domain.Entities;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace MedFlow.Infrastructure.Auth;

public class JwtTokenService : IJwtTokenService
{
    public const string SecurityStampClaim = "sst";

    private readonly string _signingKey;
    private readonly string _issuer;
    private readonly int _accessTokenMinutes;
    private readonly int _refreshTokenDays;

    public JwtTokenService(IConfiguration configuration)
    {
        _signingKey = configuration["Jwt:SigningKey"]
            ?? throw new InvalidOperationException("Jwt:SigningKey topilmadi.");
        _issuer = configuration["Jwt:Issuer"] ?? "MedFlow";
        _accessTokenMinutes = int.TryParse(configuration["Jwt:AccessTokenMinutes"], out var m) ? m : 15;
        _refreshTokenDays = int.TryParse(configuration["Jwt:RefreshTokenDays"], out var d) ? d : 14;
    }

    public (string AccessToken, DateTimeOffset ExpiresAt) CreateAccessToken(User user)
    {
        var expiresAt = DateTimeOffset.UtcNow.AddMinutes(_accessTokenMinutes);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Role, user.Role.ToString())
        };

        // Parol almashsa yoki hisob o'chirilsa stamp yangilanadi va bu token darhol rad etiladi (Program.cs: OnTokenValidated).
        if (!string.IsNullOrEmpty(user.SecurityStamp))
        {
            claims.Add(new Claim(SecurityStampClaim, user.SecurityStamp));
        }

        if (user.LinkedPatientId is { } patientId)
        {
            claims.Add(new Claim("linkedPatientId", patientId.ToString()));
        }

        if (user.LinkedNurseId is { } nurseId)
        {
            claims.Add(new Claim("linkedNurseId", nurseId.ToString()));
        }

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_signingKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: _issuer,
            audience: _issuer,
            claims: claims,
            expires: expiresAt.UtcDateTime,
            signingCredentials: credentials);

        return (new JwtSecurityTokenHandler().WriteToken(token), expiresAt);
    }

    public (string RawToken, string TokenHash, DateTimeOffset ExpiresAt) CreateRefreshToken()
    {
        var rawToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        var expiresAt = DateTimeOffset.UtcNow.AddDays(_refreshTokenDays);
        return (rawToken, HashToken(rawToken), expiresAt);
    }

    private const string OtpVerificationAudience = "MedFlow.OtpVerification";
    private const string OtpIdClaim = "otpId";
    private const string PhoneClaim = "phone";

    public string CreateOtpVerificationToken(long otpId, string phoneNumber, DateTimeOffset expiresAt)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_signingKey));
        var token = new JwtSecurityToken(
            issuer: _issuer,
            audience: OtpVerificationAudience,
            claims: new[] { new Claim(OtpIdClaim, otpId.ToString()), new Claim(PhoneClaim, phoneNumber) },
            expires: expiresAt.UtcDateTime,
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public (long OtpId, string PhoneNumber)? ValidateOtpVerificationToken(string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var parameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = _issuer,
            // Access token bilan almashtirib bo'lmasin: alohida audience.
            ValidateAudience = true,
            ValidAudience = OtpVerificationAudience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_signingKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero
        };

        try
        {
            var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
            var principal = handler.ValidateToken(token, parameters, out _);
            var otpIdValue = principal.FindFirst(OtpIdClaim)?.Value;
            var phone = principal.FindFirst(PhoneClaim)?.Value;
            if (!long.TryParse(otpIdValue, out var otpId) || string.IsNullOrEmpty(phone))
            {
                return null;
            }

            return (otpId, phone);
        }
        catch (Exception ex) when (ex is SecurityTokenException or ArgumentException)
        {
            return null;
        }
    }

    public string HashToken(string rawToken)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
        return Convert.ToHexString(bytes);
    }
}
