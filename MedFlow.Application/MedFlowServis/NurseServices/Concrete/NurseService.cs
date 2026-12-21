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

public class NurseService : StatusGenericHandler, INurseService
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

        return nurses.Select(n =>
        {
            var dto = EntityProjection<Nurse, NurseDto>.Map(n);
            dto.CompletedCoursesCount = completed.GetValueOrDefault(n.Id);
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

        foreach (var dto in items)
        {
            dto.CompletedCoursesCount = completedCounts.GetValueOrDefault(dto.Id);
        }

        return new PagedResultDto<NurseDto>
        {
            Items = items,
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize
        };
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

    public async Task<List<BusySlotDto>> GetAvailabilityAsync(int nurseId, DateTime date, CancellationToken ct = default)
    {
        var nurse = await _uow.Nurses.GetByIdAsync(nurseId, ct);
        if (nurse is null)
        {
            AddError($"{nameof(Nurse)} (Id={nurseId}) topilmadi.");
            return new List<BusySlotDto>();
        }

        // Ilgari bu yerda faqat seanslar hisobga olinardi, shuning uchun band bronli vaqt
        // ommaviy endpoint orqali "bo'sh" deb qaytarilardi (X-8 ning qolgan qismi).
        // Endi band vaqtlar yagona manbadan (NurseAvailabilityService) olinadi: seans + faol bron.
        var busySlots = await _availability.GetBusySlotsAsync(nurseId, date, ct);

        return busySlots
            .Select(slot => new BusySlotDto { From = slot.From, To = slot.To })
            .ToList();
    }

    public async Task<NurseScheduleResultDto?> GetScheduleAsync(int nurseId, CancellationToken ct = default)
    {
        if (!await NurseExistsAsync(nurseId, ct))
        {
            return null;
        }

        return await BuildScheduleResultAsync(nurseId, new List<string>(), ct);
    }

    public async Task<NurseScheduleResultDto?> SetScheduleAsync(int nurseId, SetNurseScheduleRequest request, CancellationToken ct = default)
    {
        if (!await NurseExistsAsync(nurseId, ct))
        {
            return null;
        }

        var days = request.Days ?? new List<NurseScheduleDayDto>();
        var parsed = new List<NurseWorkSchedule>();
        foreach (var day in days)
        {
            if (day.DayOfWeek is < 1 or > 7)
            {
                AddError("Hafta kuni 1 (dushanba) dan 7 (yakshanba) gacha bo'lishi kerak.");
                return null;
            }

            if (!TryParseMinutes(day.Start, out var start) || !TryParseMinutes(day.End, out var end))
            {
                AddError("Ish vaqti 'HH:mm' formatida bo'lishi kerak (masalan 09:00).");
                return null;
            }

            if (end - start < SchedulingConstants.DefaultSessionDurationMinutes)
            {
                AddError($"Ish vaqti tugashi boshlanishidan kamida {SchedulingConstants.DefaultSessionDurationMinutes} daqiqa keyin bo'lishi kerak.");
                return null;
            }

            parsed.Add(new NurseWorkSchedule { NurseId = nurseId, DayOfWeek = day.DayOfWeek, StartMinutes = start, EndMinutes = end });
        }

        if (parsed.Select(p => p.DayOfWeek).Distinct().Count() != parsed.Count)
        {
            AddError("Bir hafta kuni ikki marta berilgan.");
            return null;
        }

        var existing = await _uow.NurseWorkSchedules.Query().Where(w => w.NurseId == nurseId).ToListAsync(ct);
        foreach (var row in existing)
        {
            _uow.NurseWorkSchedules.Remove(row);
        }

        foreach (var row in parsed)
        {
            await _uow.NurseWorkSchedules.AddAsync(row, ct);
        }

        await _uow.SaveChangesAsync(ct);

        var conflicts = await FindConflictsAsync(nurseId, ClinicClock.Today, null, ct);
        return await BuildScheduleResultAsync(nurseId, conflicts, ct);
    }

    public async Task<NurseScheduleResultDto?> AddLeaveAsync(int nurseId, AddNurseLeaveRequest request, CancellationToken ct = default)
    {
        if (!await NurseExistsAsync(nurseId, ct))
        {
            return null;
        }

        if (!TryParseDate(request.FromDate, out var from) || !TryParseDate(request.ToDate, out var to))
        {
            AddError("Sana 'yyyy-MM-dd' formatida bo'lishi kerak.");
            return null;
        }

        if (to < from)
        {
            AddError("Ta'til tugash sanasi boshlanishidan oldin bo'lishi mumkin emas.");
            return null;
        }

        var fromDt = from.ToDateTime(TimeOnly.MinValue);
        var toDt = to.ToDateTime(TimeOnly.MinValue);
        if (await _uow.NurseLeaves.Query().AnyAsync(l => l.NurseId == nurseId && l.FromDate <= toDt && l.ToDate >= fromDt, ct))
        {
            AddError("Bu oraliq hamshiraning boshqa ta'tili bilan ustma-ust tushadi.");
            return null;
        }

        await _uow.NurseLeaves.AddAsync(new NurseLeave
        {
            NurseId = nurseId,
            FromDate = fromDt,
            ToDate = toDt,
            Reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim(),
            CreatedAt = DateTimeOffset.UtcNow
        }, ct);
        await _uow.SaveChangesAsync(ct);

        var conflicts = await FindConflictsAsync(nurseId, from, to, ct);
        return await BuildScheduleResultAsync(nurseId, conflicts, ct);
    }

    public async Task<NurseScheduleResultDto?> DeleteLeaveAsync(int leaveId, CancellationToken ct = default)
    {
        var leave = await _uow.NurseLeaves.GetByIdAsync(leaveId, ct);
        if (leave is null)
        {
            AddError($"{nameof(NurseLeave)} (Id={leaveId}) topilmadi.");
            return null;
        }

        _uow.NurseLeaves.Remove(leave);
        await _uow.SaveChangesAsync(ct);

        return await BuildScheduleResultAsync(leave.NurseId, new List<string>(), ct);
    }

    public async Task<List<NurseTodayStatDto>> GetDayStatsAsync(DateOnly day, CancellationToken ct = default)
    {
        var dayStr = day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var wallFrom = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var wallTo = wallFrom.AddDays(1);

        var nurses = await _uow.Nurses.Query()
            .Where(n => n.IsActive)
            .OrderBy(n => n.FullName)
            .Select(n => new { n.Id, n.FullName, n.Type, n.Rating })
            .ToListAsync(ct);

        var bookings = await _uow.Bookings.Query()
            .Where(b => !b.IsDeleted && b.BookingDate == dayStr && b.StatusId != StatusIdConst.CANCELED)
            .Select(b => new { b.NurseId, b.StatusId, b.ArrivedAt, b.StartedAt, b.FinishedAt })
            .ToListAsync(ct);

        var sessions = await _uow.Sessions.Query()
            .Where(s => s.ScheduledAt >= wallFrom && s.ScheduledAt < wallTo
                        && s.Status != SessionStatus.Cancelled && s.Status != SessionStatus.Rescheduled)
            .Select(s => new { s.NurseId, s.Status, s.ActualStartAt, s.ActualEndAt })
            .ToListAsync(ct);

        // Bron va seansni bitta ko'rinishga keltiramiz: (qabul qilinganmi, yakunlanganmi, kutilyaptimi, hozir ishdami, boshlanish, tugash)
        var visits = bookings.Select(b => new
            {
                b.NurseId,
                Received = StatusIdConst.VisitedBookingStatuses.Contains(b.StatusId),
                Finished = b.StatusId == StatusIdConst.FINISHED,
                Waiting = b.StatusId == StatusIdConst.CREATED,
                Busy = b.StatusId == StatusIdConst.ACCEPTED || b.StatusId == StatusIdConst.EXECUTING,
                Start = b.StartedAt ?? b.ArrivedAt,
                End = b.FinishedAt
            })
            .Concat(sessions.Select(s => new
            {
                s.NurseId,
                Received = s.Status is SessionStatus.Arrived or SessionStatus.InProgress or SessionStatus.Done,
                Finished = s.Status == SessionStatus.Done,
                Waiting = s.Status == SessionStatus.Pending,
                Busy = s.Status is SessionStatus.Arrived or SessionStatus.InProgress,
                Start = s.ActualStartAt,
                End = s.ActualEndAt
            }))
            .ToList();

        static string? Hm(DateTimeOffset? t) => t?.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);

        return nurses.Select(n =>
        {
            var mine = visits.Where(v => v.NurseId == n.Id).ToList();
            var worked = mine
                .Where(v => v.Start != null && v.End != null && v.End > v.Start)
                .Sum(v => (v.End!.Value - v.Start!.Value).TotalMinutes);
            return new NurseTodayStatDto
            {
                NurseId = n.Id,
                FullName = n.FullName,
                Type = n.Type.ToString(),
                Rating = n.Rating,
                Planned = mine.Count,
                Received = mine.Count(v => v.Received),
                Finished = mine.Count(v => v.Finished),
                Waiting = mine.Count(v => v.Waiting),
                WorkedMinutes = (int)Math.Round(worked),
                FirstStart = Hm(mine.Where(v => v.Start != null).Select(v => v.Start).Min()),
                LastEnd = Hm(mine.Where(v => v.End != null).Select(v => v.End).Max()),
                BusyNow = day == ClinicClock.Today && mine.Any(v => v.Busy)
            };
        }).ToList();
    }

    public async Task<NurseAvailabilityServices.NurseDayInfo?> GetDayInfoAsync(int nurseId, DateOnly day, CancellationToken ct = default)
    {
        if (!await NurseExistsAsync(nurseId, ct))
        {
            return null;
        }

        return await _availability.GetDayInfoAsync(nurseId, day, ct);
    }

    private async Task<bool> NurseExistsAsync(int nurseId, CancellationToken ct)
    {
        if (await _uow.Nurses.Query().AnyAsync(n => n.Id == nurseId, ct))
        {
            return true;
        }

        AddError($"{nameof(Nurse)} (Id={nurseId}) topilmadi.");
        return false;
    }

    private async Task<NurseScheduleResultDto> BuildScheduleResultAsync(int nurseId, List<string> conflicts, CancellationToken ct)
    {
        var today = ClinicClock.Today.ToDateTime(TimeOnly.MinValue);

        var schedule = await _uow.NurseWorkSchedules.Query()
            .Where(w => w.NurseId == nurseId)
            .OrderBy(w => w.DayOfWeek)
            .ToListAsync(ct);

        var leaves = await _uow.NurseLeaves.Query()
            .Where(l => l.NurseId == nurseId && l.ToDate >= today)
            .OrderBy(l => l.FromDate)
            .ToListAsync(ct);

        return new NurseScheduleResultDto
        {
            Schedule = schedule.Select(w => new NurseScheduleDayDto
            {
                DayOfWeek = w.DayOfWeek,
                Start = NurseAvailabilityService.FormatMinutes(w.StartMinutes),
                End = NurseAvailabilityService.FormatMinutes(w.EndMinutes)
            }).ToList(),
            Leaves = leaves.Select(l => new NurseLeaveDto
            {
                Id = l.Id,
                FromDate = l.FromDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                ToDate = l.ToDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                Reason = l.Reason
            }).ToList(),
            Conflicts = conflicts
        };
    }

    /// <summary>
    /// [from, to] oralig'idagi (to = null - cheksiz) faol bron va kutilayotgan seanslardan endi hamshira
    /// ishlamaydigan vaqtga tushganlari. Avtomatik ko'chirilmaydi - admin bemor bilan kelishadi.
    /// </summary>
    private async Task<List<string>> FindConflictsAsync(int nurseId, DateOnly from, DateOnly? to, CancellationToken ct)
    {
        var result = new List<string>();
        // Faol bronlar soni kichik - sana matnini xotirada solishtiramiz
        var bookings = await _uow.Bookings.Query()
            .Where(b => b.NurseId == nurseId && !b.IsDeleted
                        && StatusIdConst.ActiveBookingStatuses.Contains(b.StatusId))
            .Select(b => new { b.Id, b.FullName, b.Phone, b.BookingDate, b.BookingTime })
            .ToListAsync(ct);

        foreach (var b in bookings)
        {
            if (DateOnly.TryParseExact(b.BookingDate, "yyyy-MM-dd", out var d)
                && d >= from && (to is null || d <= to)
                && TimeOnly.TryParseExact(b.BookingTime, "HH:mm", out var t)
                && await _availability.GetWorkTimeProblemAsync(nurseId, new[] { new DateTimeOffset(d.ToDateTime(t), TimeSpan.Zero) }, ct) is not null)
            {
                result.Add($"Bron {b.Id}: {b.FullName} ({b.Phone}), {b.BookingDate} {b.BookingTime}");
            }
        }

        var fromDt = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        DateTimeOffset? toDt = to is { } t2 ? new DateTimeOffset(t2.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(1) : null;
        var sessions = await _uow.Sessions.Query()
            .Where(s => s.NurseId == nurseId && s.Status == SessionStatus.Pending
                        && s.ScheduledAt >= fromDt && (toDt == null || s.ScheduledAt < toDt))
            .Select(s => new { s.Id, s.CourseId, s.ScheduledAt, s.Course.Patient.FullName })
            .ToListAsync(ct);

        foreach (var s in sessions)
        {
            if (await _availability.GetWorkTimeProblemAsync(nurseId, new[] { s.ScheduledAt }, ct) is not null)
            {
                result.Add($"Kurs {s.CourseId} seansi: {s.FullName}, {s.ScheduledAt:yyyy-MM-dd HH:mm}");
            }
        }

        return result;
    }

    private static bool TryParseMinutes(string? value, out int minutes)
    {
        minutes = 0;
        if (value == "24:00")
        {
            minutes = 1440;
            return true;
        }

        if (!TimeOnly.TryParseExact(value?.Trim(), "HH:mm", out var time))
        {
            return false;
        }

        minutes = time.Hour * 60 + time.Minute;
        return true;
    }

    private static bool TryParseDate(string? value, out DateOnly date) =>
        DateOnly.TryParseExact(value?.Trim(), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out date);

    private async Task<NurseDto> ToDtoAsync(Nurse n, CancellationToken ct)
    {
        var completedCourses = await _uow.Courses.Query()
            .CountAsync(c => c.PrimaryNurseId == n.Id && c.Status == CourseStatus.Done, ct);

        var dto = EntityProjection<Nurse, NurseDto>.Map(n);
        dto.CompletedCoursesCount = completedCourses;
        return dto;
    }
}
