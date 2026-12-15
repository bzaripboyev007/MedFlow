using System.Security.Claims;
using MedFlow.Application.Common.Interfaces;

namespace MedFlow.Auth;

/// <summary>JWT'dagi NameIdentifier'dan foydalanuvchi ID'si. HttpContext yo'q bo'lsa - null.</summary>
public class HttpCurrentUser : ICurrentUser
{
    private readonly IHttpContextAccessor _accessor;

    public HttpCurrentUser(IHttpContextAccessor accessor) => _accessor = accessor;

    public long? UserId
    {
        get
        {
            var value = _accessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);
            return long.TryParse(value, out var id) ? id : null;
        }
    }
}
