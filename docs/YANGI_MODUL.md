# Yangi modul qo'shish

Misol: klinikaga **xona** (`Room`) tushunchasini qo'shamiz: admin yaratadi, hamma xodim ro'yxatini ko'radi.
Tartib pastdan yuqoriga: Domain -> DataLayer -> Application -> API -> test. Mavjud eng kichik namuna:
`ServiceTypeServices` + `ServiceTypesController`.

## 1. Entity - `MedFlow.Domain/Entities/Room.cs`

```csharp
[Table("ROOMS", Schema = "CLINIC")]
public class Room : IHaveIdProp<int>
{
    [Key, Column("ID")] public int Id { get; set; }
    [Column("NAME"), StringLength(100)] public string Name { get; set; } = null!;
    [Column("IS_ACTIVE")] public bool IsActive { get; set; }
}
```

Nomlar `SCREAMING_SNAKE_CASE`, sxema domen bo'yicha (ARCHITECTURE.md). Pul - `decimal` + `[Precision(18, 2)]`.

## 2. DbContext va konfiguratsiya

- `MedFlowDbContext`: `public DbSet<Room> Rooms => Set<Room>();`
- Indeks/cheklov kerak bo'lsa: `Persistence/Configurations/RoomConfiguration.cs` (`IEntityTypeConfiguration<Room>`),
  masalan `builder.HasIndex(r => r.Name).IsUnique();`. Invariantni bazada ushlang, faqat kodda emas.

## 3. Repository va UnitOfWork

- Interfeys: `MedFlow.Application/Common/Interfaces/Repositories/IRoomRepository.cs`
  (`IBaseRepository<Room, int>` dan meros - mavjud interfeyslarga qarang).
- Amalga oshirish: `MedFlow.DataLayer.Repository/Repositories/Room/RoomRepository.cs`
  (`BaseEntityRepository<Domain.Entities.Room, int>`).
- `IUnitOfWork` ga `IRoomRepository Rooms { get; }`, `UnitOfWork` ga lazy maydon (`ServiceTypes` kabi).

## 4. Migratsiya

```bash
dotnet ef migrations add AddRooms --project MedFlow.DataLayer.Repository --startup-project MedFlow
```

Hosil bo'lgan faylni o'qing: kutilmagan `DropColumn`/`AlterColumn` yo'qligini tekshiring.

## 5. Application: DTO, request, servis

`MedFlow.Application/MedFlowServis/RoomServices/`:

```
RoomDto.cs              // : BaseListDto<int>, ILinkToEntity<Room>  - maydonlar nomi bo'yicha avtomatik
CreateRoomRequest.cs    // [StringLength], [Range] - validatsiya atributlari
Concrete/IRoomService.cs   // : IStatusGeneric
Concrete/RoomService.cs    // : StatusGenericHandler, IRoomService
```

```csharp
public async Task<RoomDto?> CreateAsync(CreateRoomRequest request, CancellationToken ct = default)
{
    if (await _uow.Rooms.Query().AnyAsync(r => r.Name == request.Name, ct))
    {
        AddError("Bu nomli xona bor.");     // biznes xatosi - exception emas
        return null;
    }
    var room = new Room { Name = request.Name, IsActive = true };
    await _uow.Rooms.AddAsync(room, ct);
    await _uow.SaveChangesAsync(ct);
    return EntityProjection<Room, RoomDto>.Map(room);
}

public Task<List<RoomDto>> ListAsync(CancellationToken ct = default)
    => _uow.Rooms.Query().OrderBy(r => r.Name).ProjectTo<RoomDto>().ToListAsync(ct);
```

`Application/DependencyInjection.cs`: `services.AddScoped<IRoomService, RoomService>();`

Ro'yxat katta bo'lishi mumkin bo'lsa - sahifalash (`PagedResultDto`), cheksiz `ToListAsync` emas.

## 6. Ruxsat

- `PermissionCode`: `public const string RoomCreate = "Room.Create";` va `All` ro'yxatiga qo'shing.
- `RolePermissions`: qaysi rollarga berilishini yozing (odatda faqat Admin).

## 7. Controller - `MedFlow/Controllers/RoomsController.cs`

```csharp
[ApiController]
[Route("[controller]/[action]")]
public class RoomsController : ApiControllerBase
{
    private readonly IRoomService _rooms;
    public RoomsController(IRoomService rooms) => _rooms = rooms;

    [HttpPost]
    [Authorize(Policy = PermissionCode.RoomCreate)]
    public async Task<ActionResult<RoomDto>> Create([FromBody] CreateRoomRequest request, CancellationToken ct)
        => FromStatus(await _rooms.CreateAsync(request, ct), _rooms);

    [HttpGet]
    [Authorize(Roles = RoleGroups.Staff)]
    public async Task<ActionResult<List<RoomDto>>> List(CancellationToken ct)
        => Ok(await _rooms.ListAsync(ct));
}
```

Atributsiz endpoint ham himoyalangan (standart siyosat - autentifikatsiya), lekin ruxsatni doim aniq yozing.
Resurs egaligi (bemor faqat o'zinikini) - controllerda alohida tekshiriladi, ruxsat kodi buni qoplamaydi.

## 8. Test - `MedFlow.Tests/RoomTests.cs`

```csharp
[Collection("db")]
public class RoomTests
{
    private readonly TestDatabase _db;
    public RoomTests(TestDatabase db) => _db = db;

    [Fact]
    public async Task Create_RejectsDuplicateName()
    {
        await using var scope = _db.NewScope();
        var rooms = scope.ServiceProvider.GetRequiredService<IRoomService>();
        Assert.NotNull(await rooms.CreateAsync(new CreateRoomRequest { Name = "A-1" }));
        Assert.Null(await rooms.CreateAsync(new CreateRoomRequest { Name = "A-1" }));
        Assert.False(rooms.IsValid);
    }
}
```

Test biznes qoidasini tekshirsin (takror nom rad etiladi), "metod chaqirildi"ni emas.

## Tekshiruv ro'yxati

- [ ] Entity + DbSet + (kerak bo'lsa) Configuration
- [ ] Repository interfeysi, amalga oshirish, UnitOfWork
- [ ] Migratsiya ko'rib chiqilgan
- [ ] DTO, request (validatsiya), servis, DI
- [ ] PermissionCode + RolePermissions
- [ ] Controller (ruxsat atributi bilan)
- [ ] Test, `dotnet test` o'tdi
- [ ] Frontend kerak bo'lsa - `MedFlow-Repo/frontend/src/lib/` ga API funksiyasi
