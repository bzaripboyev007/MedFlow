using MedFlow.Application.MedFlowServis.AuthServices;
using MedFlow.Application.MedFlowServis.AuthServices.Concrete;
using MedFlow.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedFlow.Controllers;

/// <summary>
/// Admin hisoblari - faqat Admin. AuthController'dan alohida: u yerdagi [AllowAnonymous] action'dagi
/// [Authorize] ni bekor qilib qo'yardi.
/// </summary>
[ApiController]
[Route("[controller]/[action]")]
[Authorize(Roles = RoleGroups.Admin)]
public class AdminsController : ApiControllerBase
{
    private readonly IAdminService _admins;

    public AdminsController(IAdminService admins) => _admins = admins;

    [HttpGet]
    public async Task<ActionResult<List<AdminDto>>> GetList(CancellationToken ct)
        => Ok(await _admins.ListAsync(User.GetUserId(), ct));

    /// <summary>Adminni o'chirish: sessiyalari darhol yopiladi, telefon raqami bo'shaydi. O'zini o'chira olmaydi.</summary>
    [HttpDelete("{id:long}")]
    public async Task<ActionResult<List<AdminDto>>> Remove(long id, CancellationToken ct)
    {
        var result = await _admins.RemoveAsync(id, User.GetUserId(), ct);
        return FromStatus(result, _admins);
    }
}
