#nullable enable
using MedFlow.Domain.Enums;

namespace MedFlow.Application.MedFlowServis.NurseAvailabilityServices.Concrete;

/// <summary>Berilgan vaqtda bo'sh hamshira va uning o'sha kungi bandligi (tashriflar soni).</summary>
public sealed record FreeNurse(int Id, string FullName, NurseType Type, Gender? Gender, decimal Rating, int DayLoad);
