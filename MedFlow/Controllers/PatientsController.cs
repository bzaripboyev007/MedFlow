using MedFlow.Application.Common;
using MedFlow.Application.Common.Permissions;
using MedFlow.Application.MedFlowServis.PatientServices;
using MedFlow.Application.MedFlowServis.PatientServices.Concrete;
using MedFlow.Auth;
using MedFlow.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedFlow.Controllers;

[ApiController]
[Route("[controller]/[action]")]
public class PatientsController : ApiControllerBase
{
    private readonly IPatientService _patients;

    public PatientsController(IPatientService patients)
    {
        _patients = patients;
    }

    [HttpPost]
    [Authorize(Roles = RoleGroups.Staff)]
    public async Task<ActionResult<PatientDto>> CreateAsync([FromBody] CreatePatientRequest request, CancellationToken ct)
    {
        // Hamshira farzand kartasini faqat o'ziga biriktirilgan bemorga ochadi: aks holda istalgan begona
        // bemorni "ota-ona" qilib qo'yib, unga yangi kartaning ma'lumotini ko'rsatib qo'yish mumkin edi.
        if (request.ParentId is { } parentId && !User.IsInRole("Admin")
            && !await _patients.CanAccessPatientAsync(User, parentId, ct))
        {
            return Forbid();
        }

        var result = await _patients.CreateAsync(request, ct);
        if (!_patients.IsValid)
        {
            return FromStatus(result, _patients);
        }

        return CreatedAtAction(nameof(GetById), new { id = result!.Id }, result);
    }

    [HttpGet("{id:long}")]
    public async Task<ActionResult<PatientDto>> GetById(long id, CancellationToken ct)
    {
        if (!await _patients.CanAccessPatientAsync(User, id, ct))
        {
            return Forbid();
        }

        var result = await _patients.GetByIdAsync(id, ct);
        return FromStatus(result, _patients);
    }

    [HttpGet]
    public async Task<ActionResult<List<PatientDto>>> List([FromQuery] long? parentId, CancellationToken ct)
    {
        // Bemor faqat o'z farzandlari ro'yxatini ko'rishi mumkin (spec 5a: ota-ona faqat o'ziga bog'langan profillarga kiradi).
        // Bemor kartasiga bog'lanmagan bemor hisobi uchun filtr null bo'lib, barcha bemorlar qaytib ketmasin.
        if (User.IsPatient() && User.GetLinkedPatientId() is null)
        {
            return Forbid();
        }

        // Hamshira barcha bemorlar ro'yxatini emas, faqat o'ziga biriktirilgan bemorning farzandlarini ko'radi.
        if (User.IsNurse() && (parentId is not { } nurseParentId || !await _patients.CanAccessPatientAsync(User, nurseParentId, ct)))
        {
            return Forbid();
        }

        var effectiveParentId = User.IsPatient() ? User.GetLinkedPatientId() : parentId;
        var result = await _patients.ListAsync(effectiveParentId, ct);
        return FromStatus(result, _patients);
    }

    /// <summary>Bemor akkauntidagi bemorlar: o'zi va qo'shgan oila a'zolari (bron qilishda tanlash uchun).</summary>
    [HttpGet]
    [Authorize(Roles = RoleGroups.Patient)]
    public async Task<ActionResult<List<FamilyMemberDto>>> MyFamily(CancellationToken ct)
    {
        if (User.GetLinkedPatientId() is not { } ownerId)
        {
            return Forbid();
        }

        var result = await _patients.ListFamilyAsync(ownerId, ct);
        return FromStatus(result, _patients);
    }

    /// <summary>Bemor o'z akkauntiga oila a'zosi (farzandi yoki yaqini) qo'shadi.</summary>
    [HttpPost]
    [Authorize(Roles = RoleGroups.Patient)]
    public async Task<ActionResult<FamilyMemberDto>> AddFamilyMember([FromBody] AddFamilyMemberRequest request, CancellationToken ct)
    {
        if (User.GetLinkedPatientId() is not { } ownerId)
        {
            return Forbid();
        }

        var result = await _patients.AddFamilyMemberAsync(ownerId, request, ct);
        return FromStatus(result, _patients);
    }

    /// <summary>
    /// Bazadagi hamma bemor yozuvi: Id, F.I.O., telefon, sana, hamshira F.I.O. va holati. Yangilari birinchi.
    /// Faqat Admin (hamshira faqat o'z bemorlarini ko'radi).
    /// </summary>
    [HttpGet]
    [Authorize(Roles = RoleGroups.Admin)]
    public async Task<ActionResult<List<PatientListDto>>> GetList(CancellationToken ct)
    {
        var result = await _patients.GetListAsync(ct);
        return FromStatus(result, _patients);
    }

    /// <summary>Bemorlar paneli: F.I.O. qidiruvi, toifa filtri, saralash va sahifalash. Faqat Admin.</summary>
    [HttpPost]
    [Authorize(Roles = RoleGroups.Admin)]
    public async Task<ActionResult<PagedResultDto<PatientDto>>> SortFilter([FromBody] PatientSortFilterRequest request, CancellationToken ct)
    {
        var result = await _patients.SortFilterAsync(request, ct);
        return FromStatus(result, _patients);
    }

    /// <summary>Admin bemor parolini almashtiradi; bemorning eski sessiyalari yopiladi.</summary>
    [HttpPut("{id:long}")]
    [Authorize(Roles = RoleGroups.Admin)]
    public async Task<IActionResult> ChangePassword(long id, [FromBody] ChangePatientPasswordRequest request, CancellationToken ct)
    {
        await _patients.ChangePasswordAsync(id, request.NewPassword, ct);
        if (!_patients.IsValid)
        {
            _patients.CopyErrorsToModelState(ModelState);
            return ValidationProblem(ModelState);
        }

        return NoContent();
    }

    [HttpPut("{id:long}")]
    [Authorize(Policy = PermissionCode.PatientEdit)]
    public async Task<ActionResult<PatientDto>> Update(long id, [FromBody] UpdatePatientRequest request, CancellationToken ct)
    {
        if (!await _patients.CanAccessPatientAsync(User, id, ct))
        {
            return Forbid();
        }

        var result = await _patients.UpdateAsync(id, request, ct);
        return FromStatus(result, _patients);
    }
}
