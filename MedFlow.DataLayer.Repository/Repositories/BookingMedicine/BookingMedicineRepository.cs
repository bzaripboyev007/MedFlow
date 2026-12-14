using MedFlow.Application.Common.Interfaces.Repositories;
using MedFlow.DataLayer.Repository.Persistence;
using MedFlow.DataLayer.Repository.Repositories.Base;

namespace MedFlow.DataLayer.Repository.Repositories.BookingMedicine;

public class BookingMedicineRepository : BaseEntityRepository<Domain.Entities.BookingMedicine, long>, IBookingMedicineRepository
{
    public BookingMedicineRepository(MedFlowDbContext context) : base(context)
    {
    }
}
