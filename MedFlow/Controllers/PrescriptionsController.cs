using Microsoft.AspNetCore.RateLimiting;
using MedFlow.Application.Common;
using MedFlow.Application.Common.Permissions;
using MedFlow.Application.MedFlowServis.PatientServices.Concrete;
using MedFlow.Application.MedFlowServis.PrescriptionServices;
using MedFlow.Application.MedFlowServis.PrescriptionServices.Concrete;
using MedFlow.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedFlow.Controllers;

[ApiController]
[Route("[controller]/[action]")]
public class PrescriptionsController : ApiControllerBase
{
    private readonly IPrescriptionService _prescriptions;
    private readonly IPatientService _patients;

    public PrescriptionsController(IPrescriptionService prescriptions, IPatientService patients)
    {
        _prescriptions = prescriptions;
        _patients = patients;
    }

    [HttpPost("{patientId:long}")]
    [EnableRateLimiting(RateLimitPolicies.FileUpload)]
    // Fayl qoidasidagi chegaradan biroz katta: multipart sarlavhalari ham so'rov hajmiga kiradi.
    [RequestSizeLimit(PrescriptionFileRules.MaxFileSizeBytes + 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = PrescriptionFileRules.MaxFileSizeBytes + 1024 * 1024)]
    public async Task<ActionResult<PrescriptionDto>> Upload(long patientId, IFormFile file, CancellationToken ct)
    {
        if (!await _patients.CanAccessPatientAsync(User, patientId, ct))
        {
            return Forbid();
        }

        if (file is null || file.Length == 0)
        {
            return BadRequest(new { error = "Fayl bo'sh." });
        }

        await using var stream = file.OpenReadStream();
        var result = await _prescriptions.UploadAsync(patientId, stream, file.FileName, file.ContentType, ct);
        if (!_prescriptions.IsValid)
        {
            return FromStatus(result, _prescriptions);
        }

        return CreatedAtAction(nameof(GetById), new { id = result!.Id }, result);
    }

    [HttpGet("{id:long}")]
    public async Task<ActionResult<PrescriptionDto>> GetById(long id, CancellationToken ct)
    {
        var result = await _prescriptions.GetByIdAsync(id, ct);
        if (!_prescriptions.IsValid)
        {
            return FromStatus(result, _prescriptions);
        }

        // IDOR himoyasi: bemor - o'zi/farzandi, hamshira - o'ziga biriktirilgan bemor (Upload/ListByPatient bilan bir xil qoida).
        if (!await _patients.CanAccessPatientAsync(User, result!.PatientId, ct))
        {
            return Forbid();
        }

        return Ok(result);
    }

    [HttpGet("{patientId:long}")]
    public async Task<ActionResult<List<PrescriptionDto>>> ListByPatient(long patientId, CancellationToken ct)
    {
        if (!await _patients.CanAccessPatientAsync(User, patientId, ct))
        {
            return Forbid();
        }

        var result = await _prescriptions.ListByPatientAsync(patientId, ct);
        return FromStatus(result, _prescriptions);
    }

    [HttpPatch("{id:long}")]
    [Authorize(Policy = PermissionCode.PrescriptionVerify)]
    public async Task<ActionResult<PrescriptionDto>> Verify(long id, [FromBody] VerifyPrescriptionRequest request, CancellationToken ct)
    {
        var prescription = await _prescriptions.GetByIdAsync(id, ct);
        if (!_prescriptions.IsValid)
        {
            return FromStatus(prescription, _prescriptions);
        }

        if (!await _patients.CanAccessPatientAsync(User, prescription!.PatientId, ct))
        {
            return Forbid();
        }

        // Hamshira faqat o'z nomidan tasdiqlaydi; boshqa hamshira Id sini faqat Admin ko'rsata oladi.
        int nurseId;
        if (User.IsNurse())
        {
            if (User.GetLinkedNurseId() is not int ownId)
            {
                return Forbid();
            }

            nurseId = ownId;
        }
        else
        {
            nurseId = request.NurseId;
        }

        var result = await _prescriptions.VerifyAsync(id, nurseId, ct);
        return FromStatus(result, _prescriptions);
    }
}
