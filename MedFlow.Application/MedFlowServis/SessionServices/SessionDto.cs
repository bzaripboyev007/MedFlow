using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;
using MedFlow.Domain.Enums;

namespace MedFlow.Application.MedFlowServis.SessionServices;

/// <summary>
/// Seans. Maydonlar <see cref="Session"/> modelidan olinadi:
/// nomi bir xillari avtomatik, farqlilari <see cref="SessionDtoConfig"/> da.
/// </summary>
public class SessionDto : BaseListDto<long>, ILinkToEntity<Session>
{
    // Id - BaseListDto'da.
    public long CourseId { get; set; }
    public int SeqNo { get; set; }
    public DateTimeOffset ScheduledAt { get; set; }
    public DateTimeOffset? ActualStartAt { get; set; }
    public DateTimeOffset? ActualEndAt { get; set; }
    public int NurseId { get; set; }
    public string NurseName { get; set; } = null!;

    /// <summary>Sessiya tegishli kursning bemori - egalik (IDOR) tekshiruvi uchun.</summary>
    public long PatientId { get; set; }

    public SessionStatus Status { get; set; }
    public string? Notes { get; set; }
}
