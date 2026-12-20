using System.ComponentModel.DataAnnotations;
using System.Text;

namespace MedFlow.Application.Common;

/// <summary>
/// Yangi parol qoidalari (faqat parol o'rnatilganda; mavjud parollar bilan kirish o'zgarmaydi):
/// kamida 8 belgi, ko'pi bilan 72 bayt (BCrypt undan keyingi qismini e'tiborsiz qoldiradi) va
/// eng ko'p tarqalgan oson parollar emas.
/// </summary>
public static class PasswordPolicy
{
    public const int MaxBytes = 72;

    private static readonly HashSet<string> Common = new(StringComparer.OrdinalIgnoreCase)
    {
        "12345678", "123456789", "1234567890", "87654321", "11111111", "00000000", "12341234",
        "password", "password1", "qwertyui", "qwerty123", "11223344", "abcd1234", "1q2w3e4r",
        "medflow1", "medflow123", "parol123", "parolparol", "iloveyou", "99887766", "998998998"
    };

    /// <summary>Xato matni yoki null (parol yaroqli).</summary>
    public static string? Validate(string? password)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length < AuthConstants.MinPasswordLength)
        {
            return $"Parol kamida {AuthConstants.MinPasswordLength} belgidan iborat bo'lishi kerak.";
        }

        if (Encoding.UTF8.GetByteCount(password) > MaxBytes)
        {
            return "Parol juda uzun (ko'pi bilan 72 ta lotin belgisi).";
        }

        if (Common.Contains(password) || password.Distinct().Count() <= 2)
        {
            return "Bu parol juda oson. Harf va raqamlardan iborat boshqa parol tanlang.";
        }

        return null;
    }
}

/// <summary>So'rov modelida: <c>[StrongPassword]</c> - PasswordPolicy qoidalari.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class StrongPasswordAttribute : ValidationAttribute
{
    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        var error = PasswordPolicy.Validate(value as string);
        return error is null ? ValidationResult.Success : new ValidationResult(error, new[] { validationContext.MemberName ?? "Password" });
    }
}
