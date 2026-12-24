# MedFlow arxitekturasi

Bitta jarayonli monolit (bitta API, bitta PostgreSQL), ichida qatlamlarga bo'lingan. Mikroservis, message broker yo'q:
davriy ishlar shu jarayon ichidagi `BackgroundService`'lar bilan bajariladi.

## Qatlamlar va bog'liqlik yo'nalishi

```
                MedFlow (host: Controllers, Program.cs, Middleware, BackgroundServices)
                 |                 |                         |
                 v                 v                         v
      MedFlow.Infrastructure   MedFlow.DataLayer.Repository   |
      (JWT, BCrypt, MinIO,     (DbContext, migratsiyalar,     |
       Telegram)                repository, UnitOfWork)       |
                 \                 |                         /
                  v                v                        v
                       MedFlow.Application
               (servislar, DTO, request, interfeyslar, ruxsatlar)
                                   |
                                   v
                            MedFlow.Domain
                       (entity'lar, enum'lar)
```

Qoida: **Application tashqi qatlamlarni bilmaydi.** U faqat interfeyslarni e'lon qiladi
(`Application/Common/Interfaces`: `IUnitOfWork`, `IFileStorageService`, `INotificationSender`, `IPasswordHasher`,
`IJwtTokenService`, `ICurrentUser` ...), ularni DataLayer va Infrastructure amalga oshiradi, host esa DI orqali ulaydi.
Har qatlamning o'z `DependencyInjection.cs` i bor: `AddApplication`, `AddDataLayerRepository`, `AddInfrastructure`.

| Loyiha | Ichida |
|---|---|
| `MedFlow.Domain` | `Entities/` (jadval atributlari bilan), `Enums/`. Hech narsaga bog'liq emas (faqat EF atributlari). |
| `MedFlow.Application` | `MedFlowServis/<Domen>Services/` - servis, DTO, request; `Common/` - mapping, ruxsatlar, `ClinicClock`, yordamchilar. |
| `MedFlow.DataLayer.Repository` | `MedFlowDbContext`, `Configurations/` (fluent), `Interceptors/` (audit, auth kesh), `Migrations/`, `Repositories/`, `UnitOfWork`. |
| `MedFlow.Infrastructure` | `Auth/` (JWT, BCrypt), `FileStorage/` (MinIO), `Telegram/` (bot polling, OTP), `Notifications/`. |
| `MedFlow` | Controllerlar, `Program.cs`, middleware, background servislar, health, JSON konvertorlar. |
| `MedFlow.Tests` | xUnit, haqiqiy PostgreSQL'da integratsion testlar. |

## So'rov qanday o'tadi

```
HTTP -> ForwardedHeaders -> CorrelationId -> Serilog request log -> CORS -> ExceptionHandling
     -> Authentication (JWT + SecurityStamp) -> UserId logga -> Authorization (permission policy) -> RateLimiter
     -> Controller -> Service (StatusGenericHandler) -> IUnitOfWork / repository -> EF Core -> PostgreSQL
```

- **Controller** yupqa: ruxsat atributi, resurs egaligini tekshirish (masalan bemor faqat o'zini), servisni chaqirish,
  natijani `FromStatus(result, service)` bilan HTTP javobga aylantirish (`ApiControllerBase`).
- **Servis** `StatusGenericHandler` dan meros oladi. Biznes xatosi exception emas: `AddError("...")` va `return null`.
  Controller `IsValid=false` ni 400 (yoki 404) ga aylantiradi. Kutilmagan exception `ExceptionHandlingMiddleware` da
  500 bo'ladi, `DbUpdateConcurrencyException` esa 409.
- **Mapping**: `EntityProjection` / `ProjectTo<TDto>()`. DTO `ILinkToEntity<TEntity>` ni bildiradi, nomi bir xil
  maydonlar avtomatik, farqlilari `<Dto>Config : PerDtoConfig` da. DTO'dagi har maydon bog'langan bo'lishi shart,
  aks holda ishga tushishda xato beradi (`[IgnoreMap]` yoki `.Ignore()`).
- **UnitOfWork**: barcha repository'lar, `SaveChangesAsync`, `ExecuteInTransactionAsync`, qator/jadval qulflari
  (`pg_advisory_xact_lock`), kunlik ishni bir marta bajarish uchun `TryClaimDailyJobAsync` (`JOB_RUNS` jadvali).

## Ma'lumotlar bazasi

PostgreSQL, sxemalar domen bo'yicha: `IDM` (foydalanuvchi, token, OTP, Telegram), `ADM` (bemor, audit, xizmat jadvallari),
`HRM` (hamshira, jadval, ta'til), `CLINIC` (retsept, kurs, seans, bron), `PHARMACY` (dori, partiya, hamyon, berilgan dori),
`PAYMENT` (xizmat turi, to'lov). Jadval va ustun nomlari `SCREAMING_SNAKE_CASE`.

- Dori qoldig'i optimistik concurrency bilan (`xmin`), FEFO bo'yicha partiyadan yechiladi.
- `AuditInterceptor` har o'zgarishni `ADM.AUDIT_LOG` ga yozadi (kim, qachon, eski/yangi qiymat; `PasswordHash` yozilmaydi).
- `AuthCacheInvalidationInterceptor` parol/sessiya/hamshira faolligi o'zgarganda JWT tekshiruv keshini tozalaydi.

## Vaqt

`ClinicClock` - klinika vaqti (Asia/Tashkent). Seans va bronning rejalangan vaqti "devor soati" sifatida `+00:00`
bilan saqlanadi. `PaidAt`, `ReceivedAt`, `IssuedAt`, `AuditLog.CreatedAt` - haqiqiy UTC. Ikkalasini aralashtirmang.

## Autentifikatsiya va ruxsatlar

- Kirish: telefon + parol (`/Auth/Login`), noto'g'ri urinishlar soni cheklangan (blokirovka). Parol tiklash: Telegram'ga OTP.
- **Access token** (JWT, qisqa muddat) + **refresh token** (bazada, har yangilashda almashtiriladi).
  JWT ichida `SecurityStamp`: parol almashsa, sessiyalar yopilsa yoki hamshira ishdan bo'shatilsa, eski token ham
  rad etiladi (`Program.cs` dagi `OnTokenValidated`, 30 soniyalik kesh bilan).
- Rollar: `Patient`, `PediatricNurse`, `AdultNurse`, `Pharmacist`, `Admin`.
- Ruxsatlar: `[Authorize(Policy = PermissionCode.X)]`; rol -> ruxsat xaritasi bitta joyda: `RolePermissions`.
  Standart siyosat - autentifikatsiya shart; ochiq endpointlar `[AllowAnonymous]` bilan belgilanadi.

## Fayllar (retseptlar)

`IFileStorageService` -> `MinioFileStorageService`. Bucket yopiq, fayl API orqali (ruxsat tekshirilib) beriladi.
Yuklashda fayl turi "magic bytes" bo'yicha tekshiriladi. Bron formasida yuklanib, 24 soat ichida bronga biriktirilmagan
fayllar `MaintenanceBackgroundService` tomonidan o'chiriladi (`PENDING_UPLOADS`).

## Dori savol-javobi (sinov)

`MedicineQaServices` - yo'riqnoma bo'yicha savol-javob (RAG). Standart holatda o'chiq (`MedicineQa:Enabled`), bazaga yozmaydi.
Model `IAiModel`, yo'riqnomalar `ILeafletSource` ortida. Batafsil: `docs/DORI_SAVOL_JAVOB.md`.

## Background servislar

| Servis | Qachon | Nima qiladi |
|---|---|---|
| `MissedSessionSweepService` | har 15 daqiqa | Vaqti o'tgan seansni `Missed` qiladi, kursni surib qo'yadi |
| `ReminderBackgroundService` | har 5 daqiqa + har kuni ertalab | Bemorga eslatma; hamshiraga kun rejasi; adminga dori qoldig'i |
| `MaintenanceBackgroundService` | har soat | Biriktirilmagan fayllar, eski audit yozuvlari (`Audit:RetentionDays`) |
| `TelegramBotPollingService` | doimiy | Bot `getUpdates`: telefonni bog'lash, baho, seansni ko'chirish |

Kunlik ishlar `TryClaimDailyJobAsync` bilan bir kunda bir marta bajariladi. **Telegram polling'da qulf yo'q:**
API'ni bir nechta nusxada ishga tushirsangiz, faqat bittasida `Telegram:BotToken` bo'lsin.

## Sozlamalar

`appsettings.json` (maxfiy emas) + `appsettings.Development.json` + user-secrets (dev) / muhit o'zgaruvchilari (konteyner,
`Section__Key` ko'rinishida). Asosiy bo'limlar: `ConnectionStrings:Default`, `Jwt`, `Minio`, `Telegram`, `Pricing`,
`Cors:Origins`, `ForwardedHeaders:KnownProxies`, `Audit:RetentionDays`, `Serilog`.

## Kuzatuv

- Serilog, konsolga. Har so'rovda `CorrelationId` (`X-Correlation-ID` sarlavhasi) va `UserId`.
  Logga parol, OTP, token, retsept mazmuni yozilmaydi. `HttpClient` loglari `Warning` darajasida, chunki Telegram URL'ida bot tokeni bor.
- `/health/live`, `/health/ready` - README'da.
