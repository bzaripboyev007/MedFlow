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
        var result = await FindManyAsync(uow, new[] { (phone, fullName) }, ct);
        return result.GetValueOrDefault(Key(phone, fullName));
    }

    /// <summary>Lug'at kaliti: telefon + ism (FindManyAsync natijasidan qidirish uchun).</summary>
    public static string Key(string? phone, string? fullName)
        => $"{phone?.Trim()}|{fullName?.Trim().ToLowerInvariant()}";

    /// <summary>
    /// Bir nechta bron uchun bitta so'rov: barcha telefonlarning kartalari birdan yuklanadi, moslash xotirada.
    /// Natija: Key(telefon, ism) -> allergiya (allergiyasi borlar uchungina).
    /// </summary>
    public static async Task<Dictionary<string, string>> FindManyAsync(
        IUnitOfWork uow, IEnumerable<(string? Phone, string? FullName)> bookings, CancellationToken ct)
    {
        var result = new Dictionary<string, string>();
        var items = bookings
            .Where(b => !string.IsNullOrWhiteSpace(b.Phone))
            .Select(b => (Phone: b.Phone!.Trim(), Name: b.FullName?.Trim() ?? string.Empty,
                Forms: PhoneNumberNormalizer.StorageForms(b.Phone).Append(b.Phone!.Trim()).Distinct().ToArray()))
            .ToList();
        if (items.Count == 0) return result;

        var allForms = items.SelectMany(i => i.Forms).Distinct().ToArray();
        var candidates = await uow.Patients.Query()
            .Where(p => (p.Phone != null && allForms.Contains(p.Phone))
                        || (p.Parent != null && p.Parent.Phone != null && allForms.Contains(p.Parent.Phone)))
            .Select(p => new { p.FullName, p.Allergies, p.Phone, ParentPhone = p.Parent != null ? p.Parent.Phone : null })
            .ToListAsync(ct);

        foreach (var item in items)
        {
            var key = Key(item.Phone, item.Name);
            if (result.ContainsKey(key)) continue;

            var mine = candidates
                .Where(c => (c.Phone != null && item.Forms.Contains(c.Phone))
                            || (c.ParentPhone != null && item.Forms.Contains(c.ParentPhone)))
                .ToList();
            var match = mine.FirstOrDefault(c => string.Equals(c.FullName?.Trim(), item.Name, StringComparison.OrdinalIgnoreCase));
            if (match is null)
            {
                var owners = mine.Where(c => c.Phone != null && item.Forms.Contains(c.Phone)).ToList();
                match = owners.Count == 1 ? owners[0] : null;
            }

            if (AllergyMatcher.HasAllergies(match?.Allergies))
            {
                result[key] = match!.Allergies!.Trim();
            }
        }

        return result;
    }
}
