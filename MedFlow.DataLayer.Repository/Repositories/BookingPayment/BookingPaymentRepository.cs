using MedFlow.Application.Common.Interfaces.Repositories;
using MedFlow.DataLayer.Repository.Persistence;
using MedFlow.DataLayer.Repository.Repositories.Base;

namespace MedFlow.DataLayer.Repository.Repositories.BookingPayment;

public class BookingPaymentRepository : BaseEntityRepository<Domain.Entities.BookingPayment, long>, IBookingPaymentRepository
{
    public BookingPaymentRepository(MedFlowDbContext context) : base(context)
    {
    }
}
