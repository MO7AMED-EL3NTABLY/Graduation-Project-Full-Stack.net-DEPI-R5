using Microsoft.EntityFrameworkCore;
using MVC.BLL.DTOs;
using MVC.BLL.DTOs.Booking;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Enums;

namespace MVC.BLL.Services.Booking;

public class BookingService : IBookingService
{
    private readonly MediCareDbContext _context;

    public BookingService(MediCareDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<BookableDayDto>> GetAvailabilityAsync(Guid doctorLocationId, int daysAhead = 7)
    {
        var nowCairo = CairoTime.Now();
        var today = DateOnly.FromDateTime(nowCairo.DateTime);
        var nowTime = TimeOnly.FromDateTime(nowCairo.DateTime);
        var utcNow = DateTimeOffset.UtcNow;

        var dates = Enumerable.Range(0, daysAhead).Select(i => today.AddDays(i)).ToList();
        var lastDate = dates.Last();

        // only an active, Approved doctor at an active, non-deleted location can be booked
        var doctorId = await _context.DoctorLocations
            .AsNoTracking()
            .Where(dl => dl.DoctorLocationId == doctorLocationId
                         && dl.IsActive && !dl.IsDeleted
                         && dl.Doctor.ApprovalStatus == ApprovalStatus.Approved
                         && dl.Doctor.User.IsActive)
            .Select(dl => dl.DoctorId)
            .FirstOrDefaultAsync();

        if (doctorId is null)
            return dates.Select(d => new BookableDayDto { Date = d }).ToList();

        // vacations (they apply to every place of the doctor)
        var vacations = await _context.VacationDays
            .AsNoTracking()
            .Where(v => v.DoctorId == doctorId && v.StartDate <= lastDate && v.EndDate >= today)
            .Select(v => new { v.StartDate, v.EndDate })
            .ToListAsync();

        // weekly shifts of this location
        var shifts = await _context.Shifts
            .AsNoTracking()
            .Where(s => s.DoctorLocationId == doctorLocationId
                        && s.IsActive && !s.IsDeleted
                        && s.DoctorLocation.IsActive && !s.DoctorLocation.IsDeleted)
            .Select(s => new
            {
                s.ShiftId,
                s.StartTime,
                s.EndTime,
                s.MaxPatients,
                Days = s.ShiftDays.Select(x => x.DayOfWeek).ToList()
            })
            .ToListAsync();

        var shiftIds = shifts.Select(s => s.ShiftId).ToList();

        // exceptions: a blocked day, or special working hours for one day
        var exceptions = await _context.ShiftExceptions
            .AsNoTracking()
            .Where(e => shiftIds.Contains(e.ShiftId)
                        && e.ExceptionDate >= today && e.ExceptionDate <= lastDate)
            .Select(e => new { e.ShiftId, e.ExceptionDate, e.ExceptionType, e.StartTime, e.EndTime })
            .ToListAsync();

        // seats taken by appointments (everything except Cancelled)
        var appointmentCounts = await _context.Appointments
            .AsNoTracking()
            .Where(a => a.ShiftId != null && shiftIds.Contains(a.ShiftId.Value)
                        && a.AppointmentDate >= today && a.AppointmentDate <= lastDate
                        && a.Status != AppointmentStatus.Cancelled)
            .GroupBy(a => new { a.ShiftId, a.AppointmentDate })
            .Select(g => new { g.Key.ShiftId, g.Key.AppointmentDate, Count = g.Count() })
            .ToListAsync();

        // seats temporarily held (2 minutes) and not expired yet
        var holdCounts = await _context.BookingHolds
            .AsNoTracking()
            .Where(h => h.ShiftId != null && shiftIds.Contains(h.ShiftId.Value)
                        && h.AppointmentDate >= today && h.AppointmentDate <= lastDate
                        && h.ExpiresAtUtc > utcNow)
            .GroupBy(h => new { h.ShiftId, h.AppointmentDate })
            .Select(g => new { g.Key.ShiftId, g.Key.AppointmentDate, Count = g.Count() })
            .ToListAsync();

        // one-off extra shifts of this location in the window (Spec §6.3)
        var extras = await _context.AdditionalShifts
            .AsNoTracking()
            .Where(s => s.DoctorLocationId == doctorLocationId
                        && s.IsActive && !s.IsDeleted
                        && s.DoctorLocation.IsActive && !s.DoctorLocation.IsDeleted
                        && s.ShiftDate >= today && s.ShiftDate <= lastDate)
            .Select(s => new { s.AdditionalShiftId, s.ShiftDate, s.StartTime, s.EndTime, s.MaxPatients })
            .ToListAsync();

        var extraIds = extras.Select(s => s.AdditionalShiftId).ToList();

        var extraAppointmentCounts = await _context.Appointments
            .AsNoTracking()
            .Where(a => a.AdditionalShiftId != null && extraIds.Contains(a.AdditionalShiftId.Value)
                        && a.Status != AppointmentStatus.Cancelled)
            .GroupBy(a => a.AdditionalShiftId)
            .Select(g => new { AdditionalShiftId = g.Key!.Value, Count = g.Count() })
            .ToListAsync();

        var extraHoldCounts = await _context.BookingHolds
            .AsNoTracking()
            .Where(h => h.AdditionalShiftId != null && extraIds.Contains(h.AdditionalShiftId.Value)
                        && h.ExpiresAtUtc > utcNow)
            .GroupBy(h => h.AdditionalShiftId)
            .Select(g => new { AdditionalShiftId = g.Key!.Value, Count = g.Count() })
            .ToListAsync();

        var extraUsedSeats = extraAppointmentCounts.ToDictionary(x => x.AdditionalShiftId, x => x.Count);
        foreach (var h in extraHoldCounts)
            extraUsedSeats[h.AdditionalShiftId] = extraUsedSeats.GetValueOrDefault(h.AdditionalShiftId) + h.Count;

        var usedSeats = new Dictionary<(Guid, DateOnly), int>();
        foreach (var a in appointmentCounts)
            usedSeats[(a.ShiftId!.Value, a.AppointmentDate)] = a.Count;
        foreach (var h in holdCounts)
        {
            var key = (h.ShiftId!.Value, h.AppointmentDate);
            usedSeats[key] = usedSeats.GetValueOrDefault(key) + h.Count;
        }

        var result = new List<BookableDayDto>();
        foreach (var date in dates)
        {
            var day = new BookableDayDto { Date = date };
            result.Add(day);

            // doctor on vacation: the whole day is Off
            if (vacations.Any(v => v.StartDate <= date && v.EndDate >= date))
                continue;

            var dayShifts = new List<BookableShiftDto>();

            foreach (var s in shifts.Where(s => s.Days.Contains(date.DayOfWeek)))
            {
                var start = s.StartTime;
                var end = s.EndTime;

                var exception = exceptions.FirstOrDefault(e => e.ShiftId == s.ShiftId && e.ExceptionDate == date);
                if (exception is not null)
                {
                    // blocked: the shift does not run on this day
                    if (exception.ExceptionType == ShiftExceptionType.Blocked)
                        continue;

                    // special working hours: same shift, different times on this day
                    if (exception.StartTime.HasValue && exception.EndTime.HasValue)
                    {
                        start = exception.StartTime.Value;
                        end = exception.EndTime.Value;
                    }
                }

                // today: skip shifts that already ended
                if (date == today && end <= nowTime) continue;

                dayShifts.Add(new BookableShiftDto
                {
                    ShiftId = s.ShiftId,
                    StartTime = start,
                    EndTime = end,
                    MaxPatients = s.MaxPatients,
                    Booked = usedSeats.GetValueOrDefault((s.ShiftId, date))
                });
            }

            // extra shifts on this date (a vacation day was already skipped above)
            foreach (var s in extras.Where(s => s.ShiftDate == date))
            {
                if (date == today && s.EndTime <= nowTime) continue;

                dayShifts.Add(new BookableShiftDto
                {
                    ShiftId = s.AdditionalShiftId,
                    IsAdditional = true,
                    StartTime = s.StartTime,
                    EndTime = s.EndTime,
                    MaxPatients = s.MaxPatients,
                    Booked = extraUsedSeats.GetValueOrDefault(s.AdditionalShiftId)
                });
            }

            day.Shifts.AddRange(dayShifts.OrderBy(s => s.StartTime));
        }

        return result;
    }
}