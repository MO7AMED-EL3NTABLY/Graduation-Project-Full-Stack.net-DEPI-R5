using Microsoft.EntityFrameworkCore;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Entities.Booking;
using MVC.DAL.Enums;

namespace MVC.BLL.Services.Booking;

// One bookable occurrence: a weekly Shift on a date, or an AdditionalShift on its own date.
// Appointments and holds target exactly one of ShiftId / AdditionalShiftId (Schema: XOR CHECK).
// StartTime / EndTime are the effective times of that date (SpecialWorkingHours applied).
public sealed record BookingOccurrence
{
    public Guid? ShiftId { get; init; }
    public Guid? AdditionalShiftId { get; init; }
    public DateOnly Date { get; init; }
    public string DoctorId { get; init; } = null!;
    public string DoctorName { get; init; } = null!;
    public Guid DoctorLocationId { get; init; }
    public string LocationName { get; init; } = null!;
    public decimal VisitFee { get; init; }
    public TimeOnly StartTime { get; init; }
    public TimeOnly EndTime { get; init; }
    public int MaxPatients { get; init; }

    public bool IsAdditional => AdditionalShiftId.HasValue;
    public Guid TargetId => ShiftId ?? AdditionalShiftId!.Value;

    // The occurrence has started (Cairo time): no patient cancel, no reschedule from or to it
    public bool HasStarted(DateTimeOffset nowCairo) => CairoTime.At(Date, StartTime) <= nowCairo;
    public bool HasEnded(DateTimeOffset nowCairo) => CairoTime.At(Date, EndTime) <= nowCairo;
}

// Shared booking rules for weekly and additional shifts (Spec §6.3, §7.3 - §7.6)
internal static class BookingTargets
{
    // A target a patient may book on that date: active, non-deleted shift and location,
    // an active Approved doctor, not on vacation, not blocked; effective times applied.
    public static async Task<(BookingOccurrence? Occurrence, string? Error)> LoadBookableAsync(
        MediCareDbContext db, Guid targetId, bool isAdditional, DateOnly date)
    {
        BookingOccurrence? occurrence;

        if (isAdditional)
        {
            occurrence = await db.AdditionalShifts
                .AsNoTracking()
                .Where(s => s.AdditionalShiftId == targetId
                            && s.IsActive && !s.IsDeleted
                            && s.DoctorLocation.IsActive && !s.DoctorLocation.IsDeleted
                            && s.DoctorLocation.Doctor.ApprovalStatus == ApprovalStatus.Approved
                            && s.DoctorLocation.Doctor.User.IsActive)
                .Select(s => new BookingOccurrence
                {
                    AdditionalShiftId = s.AdditionalShiftId,
                    Date = s.ShiftDate,
                    DoctorId = s.DoctorLocation.DoctorId,
                    DoctorName = s.DoctorLocation.Doctor.User.FullName,
                    DoctorLocationId = s.DoctorLocationId,
                    LocationName = s.DoctorLocation.Location.Name,
                    VisitFee = s.DoctorLocation.VisitFee,
                    StartTime = s.StartTime,
                    EndTime = s.EndTime,
                    MaxPatients = s.MaxPatients
                })
                .FirstOrDefaultAsync();

            if (occurrence is null)
                return (null, "This shift is not available.");

            // AppointmentDate must equal ShiftDate for an additional shift
            if (occurrence.Date != date)
                return (null, "The doctor does not work on this day.");

            var onVacation = await db.VacationDays
                .AnyAsync(v => v.DoctorId == occurrence.DoctorId && v.StartDate <= date && v.EndDate >= date);
            if (onVacation)
                return (null, "The doctor is not available on this day.");

            return (occurrence, null);
        }

        var shift = await db.Shifts
            .AsNoTracking()
            .Where(s => s.ShiftId == targetId
                        && s.IsActive && !s.IsDeleted
                        && s.DoctorLocation.IsActive && !s.DoctorLocation.IsDeleted
                        && s.DoctorLocation.Doctor.ApprovalStatus == ApprovalStatus.Approved
                        && s.DoctorLocation.Doctor.User.IsActive)
            .Select(s => new
            {
                s.ShiftId,
                s.DoctorLocation.DoctorId,
                DoctorName = s.DoctorLocation.Doctor.User.FullName,
                s.DoctorLocationId,
                LocationName = s.DoctorLocation.Location.Name,
                s.DoctorLocation.VisitFee,
                s.StartTime,
                s.EndTime,
                s.MaxPatients,
                Days = s.ShiftDays.Select(d => d.DayOfWeek).ToList()
            })
            .FirstOrDefaultAsync();

        if (shift is null)
            return (null, "This shift is not available.");

        if (!shift.Days.Contains(date.DayOfWeek))
            return (null, "The doctor does not work on this day.");

        // vacation, blocked shift, or special working hours on this date
        var times = await ScheduleRules.GetEffectiveTimesAsync(
            db, shift.ShiftId, shift.DoctorId, date, shift.StartTime, shift.EndTime);
        if (times is null)
            return (null, "The doctor is not available on this day.");

        return (new BookingOccurrence
        {
            ShiftId = shift.ShiftId,
            Date = date,
            DoctorId = shift.DoctorId,
            DoctorName = shift.DoctorName,
            DoctorLocationId = shift.DoctorLocationId,
            LocationName = shift.LocationName,
            VisitFee = shift.VisitFee,
            StartTime = times.Value.Start,
            EndTime = times.Value.End,
            MaxPatients = shift.MaxPatients
        }, null);
    }

    // Describes the occurrence of an existing appointment or hold (no availability checks),
    // with the special working hours of that date if there are any
    public static async Task<BookingOccurrence?> DescribeAsync(
        MediCareDbContext db, Guid? shiftId, Guid? additionalShiftId, DateOnly date)
    {
        if (additionalShiftId is Guid extraId)
        {
            return await db.AdditionalShifts
                .AsNoTracking()
                .Where(s => s.AdditionalShiftId == extraId)
                .Select(s => new BookingOccurrence
                {
                    AdditionalShiftId = s.AdditionalShiftId,
                    Date = s.ShiftDate,
                    DoctorId = s.DoctorLocation.DoctorId,
                    DoctorName = s.DoctorLocation.Doctor.User.FullName,
                    DoctorLocationId = s.DoctorLocationId,
                    LocationName = s.DoctorLocation.Location.Name,
                    VisitFee = s.DoctorLocation.VisitFee,
                    StartTime = s.StartTime,
                    EndTime = s.EndTime,
                    MaxPatients = s.MaxPatients
                })
                .FirstOrDefaultAsync();
        }

        if (shiftId is not Guid weeklyId)
            return null;

        var occurrence = await db.Shifts
            .AsNoTracking()
            .Where(s => s.ShiftId == weeklyId)
            .Select(s => new BookingOccurrence
            {
                ShiftId = s.ShiftId,
                Date = date,
                DoctorId = s.DoctorLocation.DoctorId,
                DoctorName = s.DoctorLocation.Doctor.User.FullName,
                DoctorLocationId = s.DoctorLocationId,
                LocationName = s.DoctorLocation.Location.Name,
                VisitFee = s.DoctorLocation.VisitFee,
                StartTime = s.StartTime,
                EndTime = s.EndTime,
                MaxPatients = s.MaxPatients
            })
            .FirstOrDefaultAsync();

        if (occurrence is null)
            return null;

        var special = await db.ShiftExceptions
            .AsNoTracking()
            .Where(e => e.ShiftId == weeklyId && e.ExceptionDate == date
                        && e.ExceptionType == ShiftExceptionType.SpecialWorkingHours
                        && e.StartTime != null && e.EndTime != null)
            .Select(e => new { Start = e.StartTime!.Value, End = e.EndTime!.Value })
            .FirstOrDefaultAsync();

        return special is null ? occurrence : occurrence with { StartTime = special.Start, EndTime = special.End };
    }

    // Non-cancelled appointments of the occurrence (Confirmed, Completed and Missed take a seat)
    public static IQueryable<Appointment> AppointmentsOf(MediCareDbContext db, BookingOccurrence occurrence)
    {
        var query = db.Appointments.Where(a => a.AppointmentDate == occurrence.Date
                                               && a.Status != AppointmentStatus.Cancelled);
        return occurrence.ShiftId is Guid shiftId
            ? query.Where(a => a.ShiftId == shiftId)
            : query.Where(a => a.AdditionalShiftId == occurrence.AdditionalShiftId);
    }

    // Holds of the occurrence that haven't expired (they take a seat until ExpiresAtUtc)
    public static IQueryable<BookingHold> ActiveHoldsOf(MediCareDbContext db, BookingOccurrence occurrence, DateTimeOffset utcNow)
    {
        var query = db.BookingHolds.Where(h => h.AppointmentDate == occurrence.Date && h.ExpiresAtUtc > utcNow);
        return occurrence.ShiftId is Guid shiftId
            ? query.Where(h => h.ShiftId == shiftId)
            : query.Where(h => h.AdditionalShiftId == occurrence.AdditionalShiftId);
    }
}
