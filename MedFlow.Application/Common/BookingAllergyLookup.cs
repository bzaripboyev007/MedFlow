using MedFlow.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.Application.Common;

/// <summary>
/// Bronda bemor kartasiga bog'lovchi ustun yo'q - allergiyani telefon raqami (o'zi yoki ota-onasi) va ism bo'yicha topamiz.
/// Ism mos kelsa - o'sha bemor; aks holda raqam egasi bitta bo'lsa - u. Allergiya yozilmagan bo'lsa null.
/// </summary>
public static class BookingAllergyLookup
{
    public static async Task<string?> FindAsync(IUnitOfWork uow, string? phone, string? fullName, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;

        var forms = PhoneNumberNormalizer.StorageForms(phone).Append(phone.Trim()).Distinct().ToArray();
        var candidates = await uow.Patients.Query()
            .Where(p => (p.Phone != null && forms.Contains(p.Phone))
                        || (p.Parent != null && p.Parent.Phone != null && forms.Contains(p.Parent.Phone)))
            .Select(p => new { p.FullName, p.Allergies, OwnPhone = p.Phone != null && forms.Contains(p.Phone) })
            .ToListAsync(ct);

        var name = fullName?.Trim() ?? string.Empty;
        var match = candidates.FirstOrDefault(c => string.Equals(c.FullName?.Trim(), name, StringComparison.OrdinalIgnoreCase));
        if (match is null)
        {
            var owners = candidates.Where(c => c.OwnPhone).ToList();
            match = owners.Count == 1 ? owners[0] : null;
        }

        return AllergyMatcher.HasAllergies(match?.Allergies) ? match!.Allergies!.Trim() : null;
    }
}
