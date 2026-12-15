using MedFlow.Application.Common.Permissions;
using MedFlow.Application.MedFlowServis.PharmacyServices;
using MedFlow.Application.MedFlowServis.PharmacyServices.Concrete;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedFlow.Controllers;

[ApiController]
[Route("[controller]/[action]")]
[Authorize(Policy = PermissionCode.MedicineView)]
public class MedicinesController : ApiControllerBase
{
    private readonly IPharmacyService _pharmacy;

    public MedicinesController(IPharmacyService pharmacy)
    {
        _pharmacy = pharmacy;
    }

    [HttpPost]
    [Authorize(Policy = PermissionCode.MedicineManage)]
    public async Task<ActionResult<MedicineDto>> Create([FromBody] CreateMedicineRequest request, CancellationToken ct)
    {
        var result = await _pharmacy.CreateAsync(request, ct);
        if (!_pharmacy.IsValid)
        {
            return FromStatus(result, _pharmacy);
        }

        return CreatedAtAction(nameof(GetById), new { id = result!.Id }, result);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<MedicineDto>> GetById(int id, CancellationToken ct)
    {
        var result = await _pharmacy.GetByIdAsync(id, ct);
        return FromStatus(result, _pharmacy);
    }

    [HttpGet]
    public async Task<ActionResult<List<MedicineDto>>> List(CancellationToken ct)
    {
        var result = await _pharmacy.ListAsync(ct);
        return FromStatus(result, _pharmacy);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = PermissionCode.MedicineManage)]
    public async Task<ActionResult<MedicineDto>> Update(int id, [FromBody] UpdateMedicineRequest request, CancellationToken ct)
    {
        var result = await _pharmacy.UpdateAsync(id, request, ct);
        return FromStatus(result, _pharmacy);
    }

    [HttpPost("{id:int}")]
    [Authorize(Policy = PermissionCode.MedicineManage)]
    public async Task<ActionResult<MedicineDto>> StockIn(int id, [FromBody] StockInRequest request, CancellationToken ct)
    {
        var result = await _pharmacy.StockInAsync(id, request, ct);
        return FromStatus(result, _pharmacy);
    }

    [HttpGet]
    public async Task<ActionResult<List<MedicineDto>>> GetAlerts(CancellationToken ct)
    {
        var result = await _pharmacy.GetAlertsAsync(ct);
        return FromStatus(result, _pharmacy);
    }

    // --- Partiyalar (2.5) ---

    /// <summary>Dori partiyalari: qoldig'i borlari FEFO tartibida (birinchi beriladigani tepada).</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<List<MedicineBatchDto>>> Batches(int id, CancellationToken ct)
    {
        var result = await _pharmacy.ListBatchesAsync(id, ct);
        return FromStatus(result, _pharmacy);
    }

    /// <summary>Muddati o'tgan, lekin javonda turgan partiyalar - hisobdan chiqarish ro'yxati.</summary>
    [HttpGet]
    public async Task<ActionResult<List<MedicineBatchDto>>> Expired(CancellationToken ct)
    {
        var result = await _pharmacy.ListExpiredBatchesAsync(ct);
        return FromStatus(result, _pharmacy);
    }

    /// <summary>Muddati o'tgan partiyani hisobdan chiqarish (qoldiq 0 ga tushadi).</summary>
    [HttpPost("{batchId:long}")]
    [Authorize(Policy = PermissionCode.MedicineManage)]
    public async Task<ActionResult<MedicineBatchDto>> WriteOff(long batchId, CancellationToken ct)
    {
        var result = await _pharmacy.WriteOffAsync(batchId, ct);
        return FromStatus(result, _pharmacy);
    }
}
