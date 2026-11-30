using System.Data;
using Microsoft.EntityFrameworkCore;
using MVC.BLL.DTOs;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Entities.Booking;
using MVC.DAL.Enums;

namespace MVC.BLL.Services;

public class HoldService : IHoldService
{
    private const int HoldMinutes = 2;
    private const int MaxDaysAhead = 7;

    private readonly MediCareDbContext _context;

    public HoldService(MediCareDbContext context)
    {
        _context = context;
    }

    public async Task<HoldResultDto> CreateHoldAsync(string patientId, Guid shiftId, DateOnly date)
    {
        var nowCairo = CairoTime.Now();
        var today = DateOnly.FromDateTime(nowCairo.DateTime);
        var nowTime = TimeOnly.FromDateTime(nowCairo.DateTime);

        if (date < today || date > today.AddDays(MaxDaysAhead - 1))
            return Fail("This date is not available for booking.");

        var shift = await _context.Shifts
            .AsNoTracking()
            .Where(s => s.ShiftId == shiftId
                        && s.IsActive && !s.IsDeleted
                        && s.DoctorLocation.IsActive && !s.DoctorLocation.IsDeleted
                        && s.DoctorLocation.Doctor.ApprovalStatus == ApprovalStatus.Approved)
            .Select(s => new
            {
                s.StartTime,
                s.EndTime,
                s.MaxPatients,
                s.DoctorLocation.DoctorId,
                Days = s.ShiftDays.Select(x => x.DayOfWeek).ToList()
            })
            .FirstOrDefaultAsync();

        if (shift is null)
            return Fail("This shift is not available.");

        if (!shift.Days.Contains(date.DayOfWeek))
            return Fail("The doctor does not work on this day.");

        // vacation, blocked shift, or special working hours on this date
        var times = await ScheduleRules.GetEffectiveTimesAsync(
            _context, shiftId, shift.DoctorId, date, shift.StartTime, shift.EndTime);

        if (times is null)
            return Fail("The doctor is not available on this day.");

        if (date == today && times.Value.End <= nowTime)
            return Fail("This shift has already ended.");

        // one active booking per patient, per doctor, per day
        var alreadyBooked = await _context.Appointments.AnyAsync(a =>
            a.PatientId == patientId
            && a.DoctorId == shift.DoctorId
            && a.AppointmentDate == date
            && a.Status != AppointmentStatus.Cancelled);

        if (alreadyBooked)
            return Fail("You already have a booking with this doctor on this day.");

        // Serializable: two patients cannot take the last seat at the same moment
        await using var tx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        var utcNow = DateTimeOffset.UtcNow;

        // remove this patient's old holds and any hold that already expired
        var oldHolds = await _context.BookingHolds
            .Where(h => (h.PatientId == patientId && h.Purpose == BookingHoldPurpose.NewBooking)
                        || h.ExpiresAtUtc <= utcNow)
            .ToListAsync();
        _context.BookingHolds.RemoveRange(oldHolds);
        await _context.SaveChangesAsync();

        var confirmed = await _context.Appointments.CountAsync(a =>
            a.ShiftId == shiftId
            && a.AppointmentDate == date
            && a.Status != AppointmentStatus.Cancelled);

        var held = await _context.BookingHolds.CountAsync(h =>
            h.ShiftId == shiftId
            && h.AppointmentDate == date
            && h.ExpiresAtUtc > utcNow);

        if (confirmed + held >= shift.MaxPatients)
            return Fail("This shift is full.");

        var hold = new BookingHold
        {
            BookingHoldId = Guid.NewGuid(),
            PatientId = patientId,
            ShiftId = shiftId,
            AdditionalShiftId = null,
            AppointmentDate = date,
            Purpose = BookingHoldPurpose.NewBooking,
            OriginalAppointmentId = null,
            CreatedAtUtc = utcNow,
            ExpiresAtUtc = utcNow.AddMinutes(HoldMinutes)
        };

        _context.BookingHolds.Add(hold);
        await _context.SaveChangesAsync();
        await tx.CommitAsync();

        return new HoldResultDto { Success = true, HoldId = hold.BookingHoldId };
    }

    public async Task<BookingSummaryDto?> GetHoldSummaryAsync(Guid holdId, string patientId)
    {
        var utcNow = DateTimeOffset.UtcNow;

        // only the owner can see it, only while it has not expired, and only a NewBooking hold
        var hold = await _context.BookingHolds
            .AsNoTracking()
            .Where(h => h.BookingHoldId == holdId
                        && h.PatientId == patientId
                        && h.ExpiresAtUtc > utcNow
                        && h.Purpose == BookingHoldPurpose.NewBooking
                        && h.ShiftId != null)
            .Select(h => new
            {
                h.BookingHoldId,
                h.ShiftId,
                h.AppointmentDate,
                h.CreatedAtUtc,
                h.ExpiresAtUtc,
                DoctorId = h.Shift!.DoctorLocation.DoctorId,
                DoctorName = h.Shift!.DoctorLocation.Doctor.User.FullName,
                DoctorLocationId = h.Shift!.DoctorLocationId,
                LocationName = h.Shift!.DoctorLocation.Location.Name,
                StartTime = h.Shift!.StartTime,
                EndTime = h.Shift!.EndTime,
                VisitFee = h.Shift!.DoctorLocation.VisitFee
            })
            .FirstOrDefaultAsync();

        if (hold is null) return null;

        // show the special working hours of that day if there are any
        var times = await ScheduleRules.GetEffectiveTimesAsync(
            _context, hold.ShiftId!.Value, hold.DoctorId, hold.AppointmentDate, hold.StartTime, hold.EndTime);

        var start = times?.Start ?? hold.StartTime;
        var end = times?.End ?? hold.EndTime;

        // turn number = appointments before you + holds before you + 1
        var appointmentsBefore = await _context.Appointments.CountAsync(a =>
            a.ShiftId == hold.ShiftId
            && a.AppointmentDate == hold.AppointmentDate
            && a.Status != AppointmentStatus.Cancelled);

        var holdsBefore = await _context.BookingHolds.CountAsync(h =>
            h.ShiftId == hold.ShiftId
            && h.AppointmentDate == hold.AppointmentDate
            && h.ExpiresAtUtc > utcNow
            && h.CreatedAtUtc < hold.CreatedAtUtc);

        return new BookingSummaryDto
        {
            HoldId = hold.BookingHoldId,
            DoctorId = hold.DoctorId,
            DoctorName = hold.DoctorName,
            DoctorLocationId = hold.DoctorLocationId,
            LocationName = hold.LocationName,
            Date = hold.AppointmentDate,
            StartTime = start,
            EndTime = end,
            VisitFee = hold.VisitFee,
            TurnNumber = appointmentsBefore + holdsBefore + 1,
            ExpiresAtUtc = hold.ExpiresAtUtc
        };
    }

    private static HoldResultDto Fail(string message) =>
        new() { Success = false, Error = message };
}