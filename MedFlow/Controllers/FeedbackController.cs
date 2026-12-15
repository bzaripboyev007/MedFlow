using MedFlow.Application.MedFlowServis.FeedbackServices;
using MedFlow.Application.MedFlowServis.FeedbackServices.Concrete;
using MedFlow.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedFlow.Controllers;

/// <summary>Bemor bahosi -> hamshira reytingi.</summary>
[ApiController]
[Route("[controller]/[action]")]
public class FeedbackController : ApiControllerBase
{
    private readonly IFeedbackService _feedback;

    public FeedbackController(IFeedbackService feedback) => _feedback = feedback;

    /// <summary>Bemor o'z yakunlangan bronini baholaydi (1..5 + ixtiyoriy izoh).</summary>
    [HttpPost("{bookingId:long}")]
    [Authorize]
    public async Task<ActionResult<NurseFeedbackDto>> Booking(long bookingId, [FromBody] SubmitFeedbackRequest request, CancellationToken ct)
    {
        var result = await _feedback.SubmitForBookingAsync(bookingId, request, User.GetUserId(), ct);
        return FromStatus(result, _feedback);
    }

    /// <summary>Baholar ro'yxati: nurseId berilsa - shu hamshiraniki. Faqat Admin.</summary>
    [HttpGet]
    [Authorize(Roles = RoleGroups.Admin)]
    public async Task<ActionResult<List<NurseFeedbackDto>>> List([FromQuery] int? nurseId, [FromQuery] int take, CancellationToken ct)
        => Ok(await _feedback.ListAsync(nurseId, take == 0 ? 50 : take, ct));
}
