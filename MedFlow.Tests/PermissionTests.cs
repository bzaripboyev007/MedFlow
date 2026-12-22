using System.Reflection;
using System.Security.Claims;
using MedFlow.Application.Common.Permissions;
using MedFlow.Controllers;
using MedFlow.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedFlow.Tests;

/// <summary>
/// Rol -> ruxsat jadvali va ochiq (anonim) endpointlar ro'yxati. Ruxsat ataylab o'zgartirilsa, shu jadval ham
/// yangilanadi; tasodifan o'zgarsa (masalan, hamshiraga to'lov huquqi berilsa) test yiqiladi.
/// </summary>
public class PermissionTests
{
    private static readonly string[] NurseCodes =
    {
        PermissionCode.PatientEdit, PermissionCode.PrescriptionVerify, PermissionCode.CourseEdit, PermissionCode.BookingView,
        PermissionCode.BookingUpdateStatus, PermissionCode.SessionArrive, PermissionCode.SessionComplete,
        PermissionCode.SessionMarkMissed, PermissionCode.SessionIssueMedicine, PermissionCode.MedicineView,
    };

    private static readonly Dictionary<UserRole, string[]> Expected = new()
    {
        [UserRole.Admin] = PermissionCode.All.ToArray(),
        [UserRole.AdultNurse] = NurseCodes,
        [UserRole.PediatricNurse] = NurseCodes,
        [UserRole.Pharmacist] = new[] { PermissionCode.MedicineView, PermissionCode.MedicineManage, PermissionCode.MedicineEdit, PermissionCode.WalletPurchase },
        [UserRole.Patient] = Array.Empty<string>(),
    };

    public static IEnumerable<object[]> Matrix()
        => from role in Expected.Keys
           from code in PermissionCode.All
           select new object[] { role, code };

    [Theory]
    [MemberData(nameof(Matrix))]
    public void Role_HasExactlyExpectedPermissions(UserRole role, string code)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.Role, role.ToString()) }, "test"));
        Assert.Equal(Expected[role].Contains(code), RolePermissions.Has(user, code));
    }

    [Fact]
    public void Anonymous_NoPermissions()
    {
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity());
        Assert.All(PermissionCode.All, code => Assert.False(RolePermissions.Has(anonymous, code)));
    }

    /// <summary>Kirishsiz ochiladigan endpointlar. Yangisi qo'shilsa - ataylab shu ro'yxatga yoziladi.</summary>
    private static readonly string[] ExpectedAnonymous =
    {
        "Auth.*",
        "Bookings.Create",
        "Bookings.UploadPrescription",
        "Health.*",
        "Nurses.Available",
        "Nurses.DayInfo",
        "Nurses.PublicList",
        "ServiceTypes.Pricing",
    };

    [Fact]
    public void OnlyKnownEndpoints_AreAnonymous()
    {
        var actual = typeof(ApiControllerBase).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .SelectMany(t =>
            {
                var name = t.Name.Replace("Controller", "");
                if (t.GetCustomAttribute<AllowAnonymousAttribute>() is not null) return new[] { name + ".*" };
                return t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                    .Where(m => m.GetCustomAttribute<AllowAnonymousAttribute>() is not null)
                    .Select(m => name + "." + m.Name);
            })
            .OrderBy(x => x)
            .ToArray();

        Assert.Equal(ExpectedAnonymous.OrderBy(x => x), actual);
    }
}
