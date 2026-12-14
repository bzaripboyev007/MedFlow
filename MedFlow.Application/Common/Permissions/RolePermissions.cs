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

    /// <summary>Dorixonachi = kassir (kichik klinikada bitta odam): dori narxi, kirim, shkafga sotish, to'lov.</summary>
    private static readonly string[] PharmacistCodes =
    {
        PermissionCode.MedicineView,
        PermissionCode.MedicineManage,
        PermissionCode.WalletPurchase,
        PermissionCode.PaymentCreate
    };

    private static readonly string[] AdminOnlyCodes =
    {
        PermissionCode.NurseCreate,
        PermissionCode.NurseEdit,
        PermissionCode.ServiceTypeCreate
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
