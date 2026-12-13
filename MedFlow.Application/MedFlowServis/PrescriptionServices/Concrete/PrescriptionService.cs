using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.PrescriptionServices.Concrete;

public class PrescriptionService : StatusGenericHandler, IPrescriptionService
{
    private readonly IUnitOfWork _uow;
    private readonly IFileStorageService _fileStorage;

    public PrescriptionService(IUnitOfWork uow, IFileStorageService fileStorage)
    {
        _uow = uow;
        _fileStorage = fileStorage;
    }

    public async Task<PrescriptionDto?> UploadAsync(long patientId, Stream content, string fileName, string contentType, CancellationToken ct = default)
    {
        if (await _uow.Patients.GetByIdAsync(patientId, ct) is null)
        {
            AddError($"{nameof(Patient)} (Id={patientId}) topilmadi.");
            return null;
        }

        // Klient yuborgan contentType'ga ishonilmaydi: tur kengaytma va fayl mazmunidan aniqlanadi.
        if (!PrescriptionFileRules.TryValidate(content, fileName, out var safeContentType, out var error))
        {
            AddError(error!);
            return null;
        }

        var storageKey = await _fileStorage.SaveAsync(content, fileName, safeContentType, ct);

        var prescription = new Prescription
        {
            PatientId = patientId,
            // Bazada ochiq havola emas, faqat fayl kaliti saqlanadi.
            FileUrl = storageKey,
            CreatedAt = DateTimeOffset.UtcNow
        };

        await _uow.Prescriptions.AddAsync(prescription, ct);
        await _uow.SaveChangesAsync(ct);

        return await ToDtoAsync(prescription, ct);
    }

    public async Task<PrescriptionDto?> GetByIdAsync(long id, CancellationToken ct = default)
    {
        var prescription = await _uow.Prescriptions.GetByIdAsync(id, ct);
        if (prescription is null)
        {
            AddError($"{nameof(Prescription)} (Id={id}) topilmadi.");
            return null;
        }

        return await ToDtoAsync(prescription, ct);
    }

    public async Task<List<PrescriptionDto>> ListByPatientAsync(long patientId, CancellationToken ct = default)
    {
        // ProjectTo emas: har bir retsept uchun havola alohida (asinxron) yaratiladi.
        var prescriptions = await _uow.Prescriptions.Query()
            .Where(p => p.PatientId == patientId)
            .OrderByDescending(p => p.CreatedAt)
            .ToListAsync(ct);

        var result = new List<PrescriptionDto>(prescriptions.Count);
        foreach (var prescription in prescriptions)
        {
            result.Add(await ToDtoAsync(prescription, ct));
        }

        return result;
    }

    public async Task<PrescriptionDto?> VerifyAsync(long id, int nurseId, CancellationToken ct = default)
    {
        var prescription = await _uow.Prescriptions.GetByIdAsync(id, ct);
        if (prescription is null)
        {
            AddError($"{nameof(Prescription)} (Id={id}) topilmadi.");
            return null;
        }

        if (await _uow.Nurses.GetByIdAsync(nurseId, ct) is null)
        {
            AddError($"{nameof(Nurse)} (Id={nurseId}) topilmadi.");
            return null;
        }

        prescription.VerifiedByNurseId = nurseId;
        prescription.VerifiedAt = DateTimeOffset.UtcNow;

        _uow.Prescriptions.Update(prescription);
        await _uow.SaveChangesAsync(ct);

        return await ToDtoAsync(prescription, ct);
    }

    /// <summary>
    /// DTO'dagi FileUrl - bazadagi kalitdan har safar yangidan yaratiladigan qisqa muddatli havola.
    /// Bu metod faqat controller'dagi egalik (IDOR) tekshiruvidan o'tgan so'rovlarda chaqiriladi.
    /// </summary>
    private async Task<PrescriptionDto> ToDtoAsync(Prescription prescription, CancellationToken ct)
    {
        var dto = EntityProjection<Prescription, PrescriptionDto>.Map(prescription);
        var storageKey = PrescriptionFileRules.ToStorageKey(prescription.FileUrl);
        dto.FileUrl = storageKey.Length == 0
            ? string.Empty
            : await _fileStorage.GetDownloadUrlAsync(storageKey, ct);
        return dto;
    }
}
