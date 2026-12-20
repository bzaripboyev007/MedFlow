using System.Security.Claims;
using MedFlow.Application.MedFlowServis.PatientServices.Concrete;

namespace MedFlow.Auth;

/// <summary>
/// Bemor ma'lumotiga kirish huquqining yagona qoidasi (IDOR himoyasi):
/// Admin - hammasi; hamshira - faqat o'ziga kurs/seans orqali biriktirilgan bemor;
/// bemor - faqat o'zi yoki farzandi. Bemor kartasiga bog'lanmagan bemor hisobi hech narsaga kira olmaydi
/// (ilgari bunday holatda "!.Value" 500 xato berardi).
/// </summary>
public static class PatientAccess
{
    public static async Task<bool> CanAccessPatientAsync(this IPatientService patients, ClaimsPrincipal user, long patientId, CancellationToken ct)
    {
        if (user.IsInRole("Admin"))
        {
            return true;
        }

        if (user.IsNurse())
        {
            return user.GetLinkedNurseId() is int nurseId && await patients.IsAssignedNurseAsync(nurseId, patientId, ct);
        }

        if (user.IsPatient())
        {
            return user.GetLinkedPatientId() is long selfId && await patients.IsSelfOrChildAsync(selfId, patientId, ct);
        }

        return false;
    }
}
