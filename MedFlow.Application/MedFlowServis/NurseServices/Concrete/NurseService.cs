using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.Common.Mapping;
using MedFlow.Application.MedFlowServis.NurseAvailabilityServices.Concrete;
using MedFlow.Domain.Entities;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.NurseServices.Concrete;

public partial class NurseService : StatusGenericHandler, INurseService
{
    private readonly IUnitOfWork _uow;
    private readonly IPasswordHasher _passwordHasher;
    private readonly INurseAvailabilityService _availability;
    private readonly PricingOptions _pricing;

    public NurseService(IUnitOfWork uow, IPasswordHasher passwordHasher, INurseAvailabilityService availability, IOptions<PricingOptions> pricing)
    {
        _uow = uow;
        _pricing = pricing.Value;
        _passwordHasher = passwordHasher;
        _availability = availability;
    }

    public async Task<NurseDto?> CreateAsync(CreateNurseRequest request, CancellationToken ct = default)
    {
        // Telefon raqamni yagona E.164 ko'rinishga keltiramiz ("+998901234567") va bazadagi
        // eski ("+"siz) yozuvlar bilan ham solishtiramiz — X-5 dagi normalizatsiyaning aynan
        // shu naqshi hamshira yaratish oqimida yetishmayotgan edi (X-16). Aks holda bemor
        // "+998901234567" bilan ro'yxatdan o'tgan bo'lsa, "998901234567" bilan hamshira
        // yaratish unique index'ga urilib 500 (DbUpdateException) berardi.
        var phoneNumber = PhoneNumberNormalizer.Normalize(request.Phone);
        var phoneForms = PhoneNumberNormalizer.StorageForms(request.Phone);

        if (!PhoneNumberNormalizer.IsValidUzbek(phoneNumber))
        {
            AddError(PhoneNumberNormalizer.InvalidMessage);
            return null;
        }

        if (NameGender.MismatchMessage(request.FullName, request.Gender) is { } genderError)
        {
            AddError(genderError);
            return null;
        }

        // Ish boshlagan sana kelajakda bo'lolmaydi (staj manfiy chiqib qolardi)
        if (DateOnly.FromDateTime(request.ExperienceStartDate) > ClinicClock.Today)
        {
            AddError("Ish boshlagan sana kelajakda bo'lishi mumkin emas.");
            return null;
        }

        // Hamshira faqat bugungi sana bilan ishga olinadi, orqa sana qabul qilinmaydi
        if (DateOnly.FromDateTime(request.ExperienceStartDate) < ClinicClock.Today)
        {
            AddError("Ish boshlagan sana orqa sana bilan kiritilgan. Bugungi sanani tanlang.");
            return null;
        }

        if (await _uow.Users.Query().AnyAsync(u => phoneForms.Contains(u.PhoneNumber), ct))
        {
            AddError("Bu telefon raqami bilan foydalanuvchi allaqachon ro'yxatdan o'tgan.");
            return null;
        }

        var nurse = new Nurse
        {
            FullName = request.FullName,
            Type = request.Type,
            Gender = request.Gender,
            Phone = phoneNumber,
            Specialization = request.Specialization,
            ExperienceStartDate = request.ExperienceStartDate,
            Rating = 0,
            PricePerVisit = request.PricePerVisit > 0 ? request.PricePerVisit : _pricing.DefaultNurseVisitPrice,
            IsActive = true,
            HiredAt = DateTimeOffset.UtcNow
        };
        // Nurse va uning login hisobi (User) bitta tranzaksiyada yaratiladi: User saqlanmay
        // qolsa, tizimga kira olmaydigan "orphan" hamshira qolib ketmaydi (X-11 bilan bir xil naqsh).
        await _uow.ExecuteInTransactionAsync(async () =>
        {
            await _uow.Nurses.AddAsync(nurse, ct);
            await _uow.SaveChangesAsync(ct);

            var user = new User
            {
                Role = request.Type == NurseType.Pediatric ? UserRole.PediatricNurse : UserRole.AdultNurse,
                FullName = request.FullName,
                PhoneNumber = phoneNumber,
                PasswordHash = _passwordHasher.Hash(request.Password),
                LinkedNurseId = nurse.Id,
                CreatedAt = DateTimeOffset.UtcNow
            };
            await _uow.Users.AddAsync(user, ct);
            await _uow.SaveChangesAsync(ct);

            return user;
        }, ct);

        return await ToDtoAsync(nurse, ct);
    }

    public async Task<NurseDto?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        var nurse = await _uow.Nurses.GetByIdAsync(id, ct);    
        if (nurse is null)
        {
            AddError($"{nameof(Nurse)} (Id={id}) topilmadi.");
            return null;
        }

        return await ToDtoAsync(nurse, ct);
    }

    public async Task<List<NurseDto>> ListAsync(NurseType? type, Gender? gender, CancellationToken ct = default)
    {
        var query = _uow.Nurses.Query();
        if (type is { } t) query = query.Where(n => n.Type == t);
        if (gender is { } g) query = query.Where(n => n.Gender == g);

        var nurses = await query.OrderBy(n => n.FullName).ToListAsync(ct);

        // Yakunlangan kurslar soni hamma hamshira uchun bitta GROUP BY so'rovda (ilgari har biri uchun alohida)
        var ids = nurses.Select(n => n.Id).ToList();
        var completed = await _uow.Courses.Query()
            .Where(c => ids.Contains(c.PrimaryNurseId) && c.Status == CourseStatus.Done)
            .GroupBy(c => c.PrimaryNurseId)
            .Select(g => new { NurseId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.NurseId, x => x.Count, ct);

        var busy = await BusyNurseIdsAsync(ids, ct);

        return nurses.Select(n =>
        {
            var dto = EntityProjection<Nurse, NurseDto>.Map(n);
            dto.CompletedCoursesCount = completed.GetValueOrDefault(n.Id);
            dto.IsBusy = busy.Contains(n.Id);
            return dto;
        }).ToList();
    }

    public async Task<PagedResultDto<NurseDto>> SortFilterAsync(NurseSortFilterRequest request, CancellationToken ct = default)
    {
        var page = Math.Max(request.Page, 1);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        var query = _uow.Nurses.Query();

        var search = request.Search?.Trim();
        if (!string.IsNullOrEmpty(search))
        {
            var pattern = search.ToLower();
            query = query.Where(n => n.FullName.ToLower().Contains(pattern));
        }

        if (request.Type is { } type) query = query.Where(n => n.Type == type);
        if (request.Gender is { } gender) query = query.Where(n => n.Gender == gender);
        if (request.IsActive is { } isActive) query = query.Where(n => n.IsActive == isActive);

        query = (request.SortBy, request.SortDesc) switch
        {
            (NurseSortField.ExperienceStartDate, false) => query.OrderBy(n => n.ExperienceStartDate).ThenBy(n => n.Id),
            (NurseSortField.ExperienceStartDate, true) => query.OrderByDescending(n => n.ExperienceStartDate).ThenBy(n => n.Id),
            (NurseSortField.Rating, false) => query.OrderBy(n => n.Rating).ThenBy(n => n.Id),
            (NurseSortField.Rating, true) => query.OrderByDescending(n => n.Rating).ThenBy(n => n.Id),
            (NurseSortField.PricePerVisit, false) => query.OrderBy(n => n.PricePerVisit).ThenBy(n => n.Id),
            (NurseSortField.PricePerVisit, true) => query.OrderByDescending(n => n.PricePerVisit).ThenBy(n => n.Id),
            (NurseSortField.HiredAt, false) => query.OrderBy(n => n.HiredAt).ThenBy(n => n.Id),
            (NurseSortField.HiredAt, true) => query.OrderByDescending(n => n.HiredAt).ThenBy(n => n.Id),
            (_, true) => query.OrderByDescending(n => n.FullName).ThenBy(n => n.Id),
            _ => query.OrderBy(n => n.FullName).ThenBy(n => n.Id)
        };

        var totalCount = await query.CountAsync(ct);
        var items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ProjectTo<NurseDto>()
            .ToListAsync(ct);

        // Yakunlangan kurslar soni sahifadagi barcha hamshiralar uchun bitta so'rovda olinadi.
        var ids = items.Select(n => n.Id).ToList();
        var completedCounts = await _uow.Courses.Query()
            .Where(c => ids.Contains(c.PrimaryNurseId) && c.Status == CourseStatus.Done)
            .GroupBy(c => c.PrimaryNurseId)
            .Select(g => new { NurseId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.NurseId, x => x.Count, ct);

        var busy = await BusyNurseIdsAsync(ids, ct);

        foreach (var dto in items)
        {
            dto.CompletedCoursesCount = completedCounts.GetValueOrDefault(dto.Id);
            dto.IsBusy = busy.Contains(dto.Id);
        }

        return new PagedResultDto<NurseDto>
        {
            Items = items,
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize
        };
    }

    /// <summary>Bugun tugallanmagan ishi bor hamshiralar. Kecha boshlanib, yarim tundan o'tgan muolaja ham hisobga olinadi.</summary>
    private async Task<HashSet<int>> BusyNurseIdsAsync(List<int> nurseIds, CancellationToken ct)
    {
        var day = ClinicClock.Today;
        var today = day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var yesterday = day.AddDays(-1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var from = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var to = from.AddDays(1);

        var byBookings = await _uow.Bookings.Query()
            .Where(b => nurseIds.Contains(b.NurseId) && !b.IsDeleted
                        && ((b.BookingDate == today && StatusIdConst.ActiveBookingStatuses.Contains(b.StatusId))
                            || (b.BookingDate == yesterday
                                && (b.StatusId == StatusIdConst.ACCEPTED || b.StatusId == StatusIdConst.EXECUTING))))
            .Select(b => b.NurseId)
            .Distinct()
            .ToListAsync(ct);
        var bySessions = await _uow.Sessions.Query()
            .Where(s => nurseIds.Contains(s.NurseId) && s.ScheduledAt >= from && s.ScheduledAt < to
                        && (s.Status == SessionStatus.Pending || s.Status == SessionStatus.Arrived || s.Status == SessionStatus.InProgress))
            .Select(s => s.NurseId)
            .Distinct()
            .ToListAsync(ct);

        return byBookings.Concat(bySessions).ToHashSet();
    }

    public async Task<bool> ChangePasswordAsync(int nurseId, string newPassword, CancellationToken ct = default)
    {
        if (PasswordPolicy.Validate(newPassword) is { } passwordError)
        {
            AddError(passwordError);
            return false;
        }

        if (await _uow.Nurses.GetByIdAsync(nurseId, ct) is null)
        {
            AddError($"{nameof(Nurse)} (Id={nurseId}) topilmadi.");
            return false;
        }

        var user = await _uow.Users.Query().FirstOrDefaultAsync(u => u.LinkedNurseId == nurseId, ct);
        if (user is null)
        {
            AddError("Bu hamshiraning tizimga kirish hisobi yo'q.");
            return false;
        }

        await UserPasswordReset.ApplyAsync(_uow, _passwordHasher, user, newPassword, ct);
        await _uow.SaveChangesAsync(ct);
        return true;
    }

    public async Task<List<PublicNurseDto>> ListPublicAsync(NurseType? type, Gender? gender, CancellationToken ct = default)
    {
        var query = _uow.Nurses.Query().Where(n => n.IsActive);
        if (type is { } t) query = query.Where(n => n.Type == t);
        if (gender is { } g) query = query.Where(n => n.Gender == g);

        return await query
            .OrderBy(n => n.FullName)
            .ProjectTo<PublicNurseDto>()
            .ToListAsync(ct);
    }

    public async Task<NurseDto?> UpdateAsync(int id, UpdateNurseRequest request, CancellationToken ct = default)
    {
        var nurse = await _uow.Nurses.GetByIdAsync(id, ct);
        if (nurse is null)
        {
            AddError($"{nameof(Nurse)} (Id={id}) topilmadi.");
            return null;
        }

        var phoneNumber = PhoneNumberNormalizer.Normalize(request.Phone);
        var phoneForms = PhoneNumberNormalizer.StorageForms(request.Phone);

        if (!PhoneNumberNormalizer.IsValidUzbek(phoneNumber))
        {
            AddError(PhoneNumberNormalizer.InvalidMessage);
            return null;
        }

        if (await _uow.Users.Query().AnyAsync(u => phoneForms.Contains(u.PhoneNumber) && u.LinkedNurseId != id, ct))
        {
            AddError("Bu telefon raqami bilan foydalanuvchi allaqachon ro'yxatdan o'tgan.");
            return null;
        }

        // Faqat ism yoki jinsi o'zgarganda tekshiramiz: telefon/narxni tahrirlash eski yozuv sababli to'silmasin
        var gender = request.Gender ?? nurse.Gender;
        if ((request.FullName != nurse.FullName || gender != nurse.Gender)
            && NameGender.MismatchMessage(request.FullName, gender) is { } genderError)
        {
            AddError(genderError);
            return null;
        }

        nurse.FullName = request.FullName;
        nurse.Gender = gender;
        nurse.Type = request.Type ?? nurse.Type;
        nurse.Phone = phoneNumber;
        nurse.Specialization = request.Specialization;
        var deactivated = nurse.IsActive && !request.IsActive;
        nurse.IsActive = request.IsActive;
        nurse.PricePerVisit = request.PricePerVisit;

        _uow.Nurses.Update(nurse);

        // Hamshira tizimga telefon raqami bilan kiradi, shuning uchun login hisobi ham yangilanadi -
        // aks holda raqam o'zgargach u hali ham eski raqam bilan kirishga majbur bo'lardi.
        var user = await _uow.Users.Query().FirstOrDefaultAsync(u => u.LinkedNurseId == id, ct);
        if (user is not null)
        {
            user.FullName = request.FullName;
            user.PhoneNumber = phoneNumber;
            user.Role = nurse.Type == NurseType.Pediatric ? UserRole.PediatricNurse : UserRole.AdultNurse;
            _uow.Users.Update(user);

            // Ishdan bo'shatilgan hamshira darhol chiqariladi: refresh tokenlari bekor, access tokeni rad etiladi.
            if (deactivated)
            {
                await UserPasswordReset.RevokeAllSessionsAsync(_uow, user, ct);
            }
        }

        await _uow.SaveChangesAsync(ct);

        var dto = await ToDtoAsync(nurse, ct);
        if (deactivated)
        {
            dto.Conflicts = await FindFutureWorkAsync(id, ct);
        }

        return dto;
    }

    /// <summary>Hamshiraning kelajakdagi ochiq seans va bronlari (faolsizlantirishda ogohlantirish uchun).</summary>
    private async Task<List<string>> FindFutureWorkAsync(int nurseId, CancellationToken ct)
    {
        var now = ClinicClock.Now;
        var today = ClinicClock.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        var sessions = await _uow.Sessions.Query()
            .Where(s => s.NurseId == nurseId && s.Status == SessionStatus.Pending && s.ScheduledAt >= now)
            .OrderBy(s => s.ScheduledAt)
            .Select(s => new { s.CourseId, s.ScheduledAt, s.Course.Patient.FullName })
            .ToListAsync(ct);
        var bookings = await _uow.Bookings.Query()
            .Where(b => b.NurseId == nurseId && !b.IsDeleted && StatusIdConst.ActiveBookingStatuses.Contains(b.StatusId)
                        && string.Compare(b.BookingDate, today) >= 0)
            .OrderBy(b => b.BookingDate).ThenBy(b => b.BookingTime)
            .Select(b => new { b.Id, b.BookingDate, b.BookingTime, b.FullName })
            .ToListAsync(ct);

        var result = sessions
            .GroupBy(s => s.CourseId)
            .Select(g => $"Kurs #{g.Key} ({g.First().FullName}): {g.Count()} ta seans, birinchisi {g.First().ScheduledAt:dd.MM.yyyy HH:mm}")
            .ToList();
        result.AddRange(bookings.Select(b => $"Bron #{b.Id} ({b.FullName}): {b.BookingDate} {b.BookingTime}"));
        if (result.Count > 0)
        {
            result.Insert(0, "Hamshira faolsizlantirildi, lekin unga quyidagi ishlar biriktirilgan - boshqa hamshiraga o'tkazing:");
        }

        return result;
    }

    private async Task<NurseDto> ToDtoAsync(Nurse n, CancellationToken ct)
    {
        var completedCourses = await _uow.Courses.Query()
            .CountAsync(c => c.PrimaryNurseId == n.Id && c.Status == CourseStatus.Done, ct);

        var dto = EntityProjection<Nurse, NurseDto>.Map(n);
        dto.CompletedCoursesCount = completedCourses;
        return dto;
    }
}
