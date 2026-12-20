using System.Security.Claims;
using MedFlow.Domain.Enums;

namespace MedFlow.Application.Common.Permissions;

/// <summary>
/// Rol -> ruxsatlar statik xaritasi (hozircha DB'da alohida jadval/UI yo'q - bu avvalgi
/// RoleGroups.Admin/RoleGroups.Staff qoidalarining permission-kod shaklidagi aynan tarjimasi).
/// </summary>
public static class RolePermissions
{
    /// <summary>Hamshira: bemor bilan ishlash. Pul va dori narxi/kirimiga ruxsat yo'q.</summary>
    private static readonly string[] NurseCodes =
    {
        PermissionCode.PatientEdit,
        PermissionCode.PrescriptionVerify,
        PermissionCode.CourseEdit,
        PermissionCode.BookingView,
        PermissionCode.BookingUpdateStatus,
        PermissionCode.SessionArrive,
        PermissionCode.SessionComplete,
        PermissionCode.SessionMarkMissed,
        PermissionCode.SessionIssueMedicine,
        PermissionCode.MedicineView
    };

    /// <summary>
    /// Dorixonachi: dori qo'shish, narx, omborga kirim, partiyani hisobdan chiqarish va shkafga sotish.
    /// Bu amallarning hammasi audit logga yoziladi. To'lov qabul qilish (PaymentCreate) - faqat Admin.
    /// </summary>
    private static readonly string[] PharmacistCodes =
    {
        PermissionCode.MedicineView,
        PermissionCode.MedicineManage,
        PermissionCode.MedicineEdit,
        PermissionCode.WalletPurchase
    };

    private static readonly string[] AdminOnlyCodes =
    {
        PermissionCode.NurseCreate,
        PermissionCode.NurseEdit,
        PermissionCode.ServiceTypeCreate,
        // To'lov yozish faqat Admin'da: hamshira yoki dorixonachi istalgan kurs/bron uchun to'lov yoza olmasin.
        // (Dori narxi va kirimi - dorixonachi + Admin, hamshirada yo'q.)
        PermissionCode.PaymentCreate
    };

    private static readonly IReadOnlyDictionary<string, HashSet<string>> RoleMap = new Dictionary<string, HashSet<string>>
    {
        [nameof(UserRole.Admin)] = new HashSet<string>(NurseCodes.Concat(PharmacistCodes).Concat(AdminOnlyCodes)),
        [nameof(UserRole.PediatricNurse)] = new HashSet<string>(NurseCodes),
        [nameof(UserRole.AdultNurse)] = new HashSet<string>(NurseCodes),
        [nameof(UserRole.Pharmacist)] = new HashSet<string>(PharmacistCodes),
        [nameof(UserRole.Patient)] = new HashSet<string>()
    };

    public static bool Has(ClaimsPrincipal user, string code)
    {
        foreach (var (role, codes) in RoleMap)
        {
            if (user.IsInRole(role) && codes.Contains(code))
            {
                return true;
            }
        }

        return false;
    }
}
