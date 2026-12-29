using MedFlow.Domain.Enums;

namespace MedFlow.Application.MedFlowServis.BookingServices;

/// <summary>Bron bo'yicha bitta pul kirimi.</summary>
public class BookingPaymentDto
{
    public long Id { get; set; }
    public decimal Amount { get; set; }
    public PaymentMethod Method { get; set; }
    public string? Note { get; set; }
    public string? ReceivedByName { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
}

/// <summary>To'lov ma'lumoti bor bron DTO'lari (ro'yxatlarda bitta so'rov bilan to'ldiriladi).</summary>
public interface IHaveBookingPayments
{
    long Id { get; }
    decimal GrandTotal { get; }
    List<BookingPaymentDto> Payments { get; set; }
    decimal PaidTotal { get; set; }
}

public class ReceiveBookingPaymentRequest
{
    public decimal Amount { get; set; }
    public PaymentMethod Method { get; set; } = PaymentMethod.Cash;
    public string? Note { get; set; }

    /// <summary>
    /// Bronni "to'landi"ga o'tkazish: bitta yoki bir nechta qism (masalan, yarmi naqd, yarmi karta).
    /// Qismlar jami qolgan qarzga aniq teng bo'lishi shart. Berilsa, Amount va Method hisobga olinmaydi.
    /// </summary>
    public List<PaymentPartRequest>? Parts { get; set; }
}

public class PaymentPartRequest
{
    public decimal Amount { get; set; }
    public PaymentMethod Method { get; set; }
}

/// <summary>Qarzdorlar ro'yxati: yakunlangan, lekin to'liq to'lanmagan bronlar.</summary>
public class BookingDebtorsDto
{
    public decimal TotalDebt { get; set; }
    public int Count { get; set; }
    public List<GetListBronDto> Items { get; set; } = new();
}
