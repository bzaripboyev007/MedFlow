namespace MedFlow.Application.Common.Permissions;

public static class PermissionCode
{
    public const string PatientEdit = "Patient.Edit";
    public const string NurseCreate = "Nurse.Create";
    public const string NurseEdit = "Nurse.Edit";
    public const string PrescriptionVerify = "Prescription.Verify";
    public const string CourseEdit = "Course.Edit";
    public const string BookingView = "Booking.View";
    public const string BookingUpdateStatus = "Booking.UpdateStatus";
    public const string SessionArrive = "Session.Arrive";
    public const string SessionComplete = "Session.Complete";
    public const string SessionMarkMissed = "Session.MarkMissed";
    public const string SessionIssueMedicine = "Session.IssueMedicine";
    /// <summary>Dorilar ro'yxati va qoldig'ini ko'rish (hamshira ham).</summary>
    public const string MedicineView = "Medicine.View";
    /// <summary>Muddati o'tgan partiyani hisobdan chiqarish - dorixonachi/admin.</summary>
    public const string MedicineManage = "Medicine.Manage";

    /// <summary>Dori yaratish, narxini o'zgartirish va omborga kirim - dorixonachi/admin (hamshirada yo'q).</summary>
    public const string MedicineEdit = "Medicine.Edit";
    public const string WalletPurchase = "Wallet.Purchase";
    public const string ServiceTypeCreate = "ServiceType.Create";
    public const string PaymentCreate = "Payment.Create";

    public static readonly IReadOnlyList<string> All = new[]
    {
        PatientEdit,
        NurseCreate,
        NurseEdit,
        PrescriptionVerify,
        CourseEdit,
        BookingView,
        BookingUpdateStatus,
        SessionArrive,
        SessionComplete,
        SessionMarkMissed,
        SessionIssueMedicine,
        MedicineView,
        MedicineManage,
        MedicineEdit,
        WalletPurchase,
        ServiceTypeCreate,
        PaymentCreate
    };
}
