using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.ServiceTypeServices.Concrete;

public class ServiceTypeService : StatusGenericHandler, IServiceTypeService
{
    private readonly IUnitOfWork _uow;

    public ServiceTypeService(IUnitOfWork uow)
    {
        _uow = uow;
    }

    public async Task<ServiceTypeDto?> CreateAsync(CreateServiceTypeRequest request, CancellationToken ct = default)
    {
        var serviceType = new ServiceType
        {
            Name = request.Name,
            PricePerSession = request.PricePerSession,
            IsActive = true
        };

        await _uow.ServiceTypes.AddAsync(serviceType, ct);
        await _uow.SaveChangesAsync(ct);

        return EntityProjection<ServiceType, ServiceTypeDto>.Map(serviceType);
    }

    public async Task<ServiceTypeDto?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        var serviceType = await _uow.ServiceTypes.GetByIdAsync(id, ct);
        if (serviceType is null)
        {
            AddError($"{nameof(ServiceType)} (Id={id}) topilmadi.");
            return null;
        }

        return EntityProjection<ServiceType, ServiceTypeDto>.Map(serviceType);
    }

    public async Task<List<ServiceTypeDto>> ListAsync(CancellationToken ct = default)
    {
        return await _uow.ServiceTypes.Query()
            .OrderBy(s => s.Name)
            .ProjectTo<ServiceTypeDto>()
            .ToListAsync(ct);
    }
}
