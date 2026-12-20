namespace MedFlow.Application.MedFlowServis.AuditServices;

public class AuditLogDto
{
    public long Id { get; set; }
    public long? UserId { get; set; }

    /// <summary>null - tizim.</summary>
    public string? UserName { get; set; }
    public string? UserRole { get; set; }
    public string Entity { get; set; } = null!;
    public string EntityId { get; set; } = null!;
    public string Action { get; set; } = null!;

    /// <summary>JSON: {"Price": {"Old": 5000, "New": 7000}}.</summary>
    public string Changes { get; set; } = null!;

    /// <summary>Klinika mahalliy vaqti (UTC+5).</summary>
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Logda o'zgarish qilgan foydalanuvchi ("Kim" filtri uchun).</summary>
public class AuditUserDto
{
    public long Id { get; set; }
    public string FullName { get; set; } = null!;
    public string Role { get; set; } = null!;
}

public class AuditFilterRequest
{
    public string? Entity { get; set; }
    public string? EntityId { get; set; }
    public long? UserId { get; set; }

    /// <summary>Added / Modified / Deleted.</summary>
    public string? Action { get; set; }

    /// <summary>Mahalliy kun, ikkala chegara ham kiradi.</summary>
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }

    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 50;
}
