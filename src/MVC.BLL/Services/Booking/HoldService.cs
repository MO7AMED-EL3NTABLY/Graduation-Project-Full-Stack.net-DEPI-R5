using System.Data;
using Microsoft.EntityFrameworkCore;
using MVC.BLL.DTOs;
using MVC.BLL.DTOs.Booking;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Entities.Booking;
using MVC.DAL.Enums;

namespace MVC.BLL.Services.Booking;

public class HoldService : IHoldService
{
    private const int HoldMinutes = 2;
    private const int MaxDaysAhead = 7;

    private readonly MediCareDbContext _context;

    public HoldService(MediCareDbContext context)
    {
        _context = context;
    }

    // shiftId is a weekly ShiftId, or an AdditionalShiftId when isAdditional is true
    public async Task<HoldResultDto> CreateHoldAsync(string patientId, Guid shiftId, DateOnly date, bool isAdditional = false)
    {
        var nowCairo = CairoTime.Now();
        var today = DateOnly.FromDateTime(nowCairo.DateTime);

        if (date < today || date > today.AddDays(MaxDaysAhead - 1))
            return Fail("This date is not available for booking.");

        // active shift / location / doctor, the right day, no vacation or blocked day
        var (occurrence, error) = await BookingTargets.LoadBookableAsync(_context, shiftId, isAdditional, date);
        if (occurrence is null)
            return Fail(error!);

        // a new booking may target an occurrence in progress, but not one that ended
        if (occurrence.HasEnded(nowCairo))
            return Fail("This shift has already ended.");

        // one active booking per patient, per doctor, per day
        var alreadyBooked = await _context.Appointments.AnyAsync(a =>
            a.PatientId == patientId
            && a.DoctorId == occurrence.DoctorId
            && a.AppointmentDate == date
            && a.Status != AppointmentStatus.Cancelled);

        if (alreadyBooked)
            return Fail("You already have a booking with this doctor on this day.");

        // Serializable: two patients cannot take the last seat at the same moment
        await using var tx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        var utcNow = DateTimeOffset.UtcNow;

        // one active hold per patient across the system: remove the patient's old holds
        // (new booking or reschedule) and any hold that already expired
        var oldHolds = await _context.BookingHolds
            .Where(h => h.PatientId == patientId || h.ExpiresAtUtc <= utcNow)
            .ToListAsync();
        _context.BookingHolds.RemoveRange(oldHolds);
        await _context.SaveChangesAsync();

        var confirmed = await BookingTargets.AppointmentsOf(_context, occurrence).CountAsync();
        var held = await BookingTargets.ActiveHoldsOf(_context, occurrence, utcNow).CountAsync();

        if (confirmed + held >= occurrence.MaxPatients)
            return Fail("This shift is full.");

        var hold = new BookingHold
        {
            BookingHoldId = Guid.NewGuid(),
            PatientId = patientId,
            ShiftId = occurrence.ShiftId,
            AdditionalShiftId = occurrence.AdditionalShiftId,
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
                        && h.Purpose == BookingHoldPurpose.NewBooking)
            .Select(h => new { h.BookingHoldId, h.ShiftId, h.AdditionalShiftId, h.AppointmentDate, h.CreatedAtUtc, h.ExpiresAtUtc })
            .FirstOrDefaultAsync();

        if (hold is null) return null;

        // weekly or extra shift, with the special working hours of that day if there are any
        var occurrence = await BookingTargets.DescribeAsync(_context, hold.ShiftId, hold.AdditionalShiftId, hold.AppointmentDate);
        if (occurrence is null) return null;

        // turn number = appointments before you + holds before you + 1
        var appointmentsBefore = await BookingTargets.AppointmentsOf(_context, occurrence).CountAsync();
        var holdsBefore = await BookingTargets.ActiveHoldsOf(_context, occurrence, utcNow)
            .CountAsync(h => h.CreatedAtUtc < hold.CreatedAtUtc);

        return new BookingSummaryDto
        {
            HoldId = hold.BookingHoldId,
            DoctorId = occurrence.DoctorId,
            DoctorName = occurrence.DoctorName,
            DoctorLocationId = occurrence.DoctorLocationId,
            LocationName = occurrence.LocationName,
            Date = hold.AppointmentDate,
            StartTime = occurrence.StartTime,
            EndTime = occurrence.EndTime,
            VisitFee = occurrence.VisitFee,
            TurnNumber = appointmentsBefore + holdsBefore + 1,
            ExpiresAtUtc = hold.ExpiresAtUtc
        };
    }

    private static HoldResultDto Fail(string message) =>
        new() { Success = false, Error = message };
}
