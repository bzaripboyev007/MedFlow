using MedFlow.Application.MedFlowServis.AuthServices.Concrete;
using MedFlow.Application.MedFlowServis.BookingServices.Concrete;
using MedFlow.Application.MedFlowServis.CourseServices.Concrete;
using MedFlow.Application.MedFlowServis.DashboardServices.Concrete;
using MedFlow.Application.MedFlowServis.MedicineQaServices;
using MedFlow.Application.MedFlowServis.MedicineQaServices.Concrete;
using MedFlow.Application.MedFlowServis.NurseAssignmentServices.Concrete;
using MedFlow.Application.MedFlowServis.NurseAvailabilityServices.Concrete;
using MedFlow.Application.MedFlowServis.NurseServices.Concrete;
using MedFlow.Application.MedFlowServis.OtpServices.Concrete;
using MedFlow.Application.MedFlowServis.PatientServices.Concrete;
using MedFlow.Application.MedFlowServis.PaymentServices.Concrete;
using MedFlow.Application.MedFlowServis.PharmacyServices.Concrete;
using MedFlow.Application.MedFlowServis.PharmacyServices.Stock;
using MedFlow.Application.MedFlowServis.ReminderServices.Concrete;
using MedFlow.Application.MedFlowServis.PrescriptionServices.Concrete;
using MedFlow.Application.MedFlowServis.ServiceTypeServices.Concrete;
using MedFlow.Application.MedFlowServis.EnumStatusServices.Concrete;
using MedFlow.Application.MedFlowServis.SessionServices.Concrete;
using MedFlow.Application.MedFlowServis.WalletServices.Concrete;
using Microsoft.Extensions.DependencyInjection;

namespace MedFlow.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<MedFlow.Application.MedFlowServis.AuditServices.Concrete.IAuditService, MedFlow.Application.MedFlowServis.AuditServices.Concrete.AuditService>();
        services.AddScoped<MedFlow.Application.MedFlowServis.FeedbackServices.Concrete.IFeedbackService, MedFlow.Application.MedFlowServis.FeedbackServices.Concrete.FeedbackService>();
        services.AddScoped<IPatientService, PatientService>();
        services.AddScoped<INurseService, NurseService>();
        services.AddScoped<INurseAvailabilityService, NurseAvailabilityService>();
        services.AddScoped<INurseAssignmentService, NurseAssignmentService>();
        services.AddScoped<IPrescriptionService, PrescriptionService>();
        services.AddScoped<ICourseService, CourseService>();
        services.AddScoped<ISessionService, SessionService>();
        services.AddScoped<IPharmacyService, PharmacyService>();
        services.AddScoped<IWalletService, WalletService>();
        services.AddScoped<IServiceTypeService, ServiceTypeService>();
        services.AddScoped<IEnumStatusService, EnumStatusService>();
        services.AddScoped<IPaymentService, PaymentService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IOtpService, OtpService>();
        services.AddScoped<IBookingService, BookingService>();
        services.AddScoped<MedFlow.Application.MedFlowServis.ReportServices.IReportService, MedFlow.Application.MedFlowServis.ReportServices.ReportService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<IReminderService, ReminderService>();
        services.AddScoped<IMedicineStockService, MedicineStockService>();
        services.AddSingleton<LeafletVectorCache>();
        services.AddScoped<LeafletSearch>();
        services.AddScoped<LeafletAnswerer>();
        services.AddScoped<IMedicineQaService, MedicineQaService>();


        return services;
    }
}
