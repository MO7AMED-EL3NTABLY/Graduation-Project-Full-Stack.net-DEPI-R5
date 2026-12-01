using System.Data;
using Microsoft.EntityFrameworkCore;
using MVC.BLL.DTOs;
using MVC.BLL.DTOs.Booking;
using MVC.BLL.DTOs.Notifications;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Entities.Booking;
using MVC.DAL.Enums;

namespace MVC.BLL.Services.Booking;

// Spec §7.6 / Schema (Appointments, BookingHolds, Reminders, Notifications):
// - only a Confirmed appointment, and only before its original shift starts
// - the target is another not-yet-started occurrence (weekly or extra shift) of the same doctor, within 7 days
// - on success ONE transaction updates the SAME Appointment row (same AppointmentId): target, date, BookedAtUtc, VisitFee
// - only after success, the appointment's Reminder and Notification rows are physically deleted,
//   then a new AppointmentConfirmed (patient + doctor) and a new reminder are created
// - an expired hold or a failed reschedule leaves the appointment, reminders and notifications unchanged
public class RescheduleService : IRescheduleService
{
    private const int HoldMinutes = 2;
    private const int MaxDaysAhead = 7;

    private readonly MediCareDbContext _context;
    private readonly INotificationService _notifications;
    private readonly IReminderService _reminders;

    public RescheduleService(
        MediCareDbContext context,
        INotificationService notifications,
        IReminderService reminders)
    {
        _context = context;
        _notifications = notifications;
        _reminders = reminders;
    }

    // The appointment the patient wants to change
    public async Task<RescheduleContextDto?> GetContextAsync(Guid appointmentId, string patientId)
    {
        var a = await _context.Appointments
            .AsNoTracking()
            .Where(x => x.AppointmentId == appointmentId
                        && x.PatientId == patientId
                        && x.Status == AppointmentStatus.Confirmed)
            .Select(x => new { x.AppointmentId, x.DoctorId, x.ShiftId, x.AdditionalShiftId, x.AppointmentDate })
            .FirstOrDefaultAsync();

        if (a is null) return null;

        var occurrence = await BookingTargets.DescribeAsync(_context, a.ShiftId, a.AdditionalShiftId, a.AppointmentDate);
        if (occurrence is null) return null;

        return new RescheduleContextDto
        {
            AppointmentId = a.AppointmentId,
            DoctorId = a.DoctorId,
            DoctorLocationId = occurrence.DoctorLocationId,
            ShiftId = occurrence.TargetId,
            IsAdditional = occurrence.IsAdditional,
            LocationName = occurrence.LocationName,
            Date = a.AppointmentDate,
            StartTime = occurrence.StartTime,
            EndTime = occurrence.EndTime,
            CanReschedule = !occurrence.HasStarted(CairoTime.Now())
        };
    }

    // shiftId is an AdditionalShiftId when isAdditional is true
    public async Task<HoldResultDto> CreateHoldAsync(string patientId, Guid appointmentId, Guid shiftId, DateOnly date, bool isAdditional = false)
    {
        var original = await _context.Appointments
            .AsNoTracking()
            .Where(a => a.AppointmentId == appointmentId
                        && a.PatientId == patientId
                        && a.Status == AppointmentStatus.Confirmed)
            .Select(a => new { a.AppointmentId, a.DoctorId, a.ShiftId, a.AdditionalShiftId, a.AppointmentDate })
            .FirstOrDefaultAsync();

        if (original is null)
            return Fail("Appointment not found.");

        var nowCairo = CairoTime.Now();

        var originalOccurrence = await BookingTargets.DescribeAsync(
            _context, original.ShiftId, original.AdditionalShiftId, original.AppointmentDate);
        if (originalOccurrence is null || originalOccurrence.HasStarted(nowCairo))
            return Fail("Changing the appointment is only possible before the shift starts.");

        var today = DateOnly.FromDateTime(nowCairo.DateTime);
        if (date < today || date > today.AddDays(MaxDaysAhead - 1))
            return Fail("This date is not available for booking.");

        if (originalOccurrence.TargetId == shiftId && originalOccurrence.IsAdditional == isAdditional
            && original.AppointmentDate == date)
            return Fail("Please choose a different day or shift.");

        // active shift / location / doctor, the right day, no vacation or blocked day
        var (occurrence, error) = await BookingTargets.LoadBookableAsync(_context, shiftId, isAdditional, date);
        if (occurrence is null)
            return Fail(error!);

        if (occurrence.DoctorId != original.DoctorId)
            return Fail("You can only change the appointment with the same doctor.");

        // a reschedule target must not have started (unlike a new booking)
        if (occurrence.HasStarted(nowCairo))
            return Fail("This shift has already started. Please choose another one.");

        // one active booking per patient, per doctor, per day (the appointment being changed does not count)
        var duplicate = await _context.Appointments.AnyAsync(a =>
            a.AppointmentId != original.AppointmentId
            && a.PatientId == patientId
            && a.DoctorId == occurrence.DoctorId
            && a.AppointmentDate == date
            && a.Status != AppointmentStatus.Cancelled);

        if (duplicate)
            return Fail("You already have a booking with this doctor on this day.");

        await using var tx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        var utcNow = DateTimeOffset.UtcNow;

        // one active hold per patient: remove this patient's old holds and any hold that already expired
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
            Purpose = BookingHoldPurpose.Reschedule,
            OriginalAppointmentId = original.AppointmentId,
            CreatedAtUtc = utcNow,
            ExpiresAtUtc = utcNow.AddMinutes(HoldMinutes)
        };

        _context.BookingHolds.Add(hold);
        await _context.SaveChangesAsync();
        await tx.CommitAsync();

        return new HoldResultDto { Success = true, HoldId = hold.BookingHoldId };
    }

    public async Task<RescheduleSummaryDto?> GetSummaryAsync(Guid holdId, string patientId)
    {
        var utcNow = DateTimeOffset.UtcNow;

        var hold = await _context.BookingHolds
            .AsNoTracking()
            .Where(h => h.BookingHoldId == holdId
                        && h.PatientId == patientId
                        && h.ExpiresAtUtc > utcNow
                        && h.Purpose == BookingHoldPurpose.Reschedule
                        && h.OriginalAppointmentId != null)
            .Select(h => new
            {
                h.BookingHoldId,
                h.ShiftId,
                h.AdditionalShiftId,
                h.AppointmentDate,
                h.CreatedAtUtc,
                h.ExpiresAtUtc,
                OriginalAppointmentId = h.OriginalAppointmentId!.Value,
                OldShiftId = h.OriginalAppointment!.ShiftId,
                OldAdditionalShiftId = h.OriginalAppointment!.AdditionalShiftId,
                OldDate = h.OriginalAppointment!.AppointmentDate
            })
            .FirstOrDefaultAsync();

        if (hold is null) return null;

        var newOccurrence = await BookingTargets.DescribeAsync(_context, hold.ShiftId, hold.AdditionalShiftId, hold.AppointmentDate);
        var oldOccurrence = await BookingTargets.DescribeAsync(_context, hold.OldShiftId, hold.OldAdditionalShiftId, hold.OldDate);
        if (newOccurrence is null || oldOccurrence is null) return null;

        // turn number = appointments before you + holds before you + 1
        var appointmentsBefore = await BookingTargets.AppointmentsOf(_context, newOccurrence).CountAsync();
        var holdsBefore = await BookingTargets.ActiveHoldsOf(_context, newOccurrence, utcNow)
            .CountAsync(h => h.CreatedAtUtc < hold.CreatedAtUtc);

        return new RescheduleSummaryDto
        {
            HoldId = hold.BookingHoldId,
            OriginalAppointmentId = hold.OriginalAppointmentId,
            DoctorId = newOccurrence.DoctorId,
            DoctorName = newOccurrence.DoctorName,
            DoctorLocationId = newOccurrence.DoctorLocationId,
            OldLocationName = oldOccurrence.LocationName,
            OldDate = hold.OldDate,
            OldStartTime = oldOccurrence.StartTime,
            OldEndTime = oldOccurrence.EndTime,
            NewLocationName = newOccurrence.LocationName,
            NewDate = hold.AppointmentDate,
            NewStartTime = newOccurrence.StartTime,
            NewEndTime = newOccurrence.EndTime,
            VisitFee = newOccurrence.VisitFee,
            TurnNumber = appointmentsBefore + holdsBefore + 1,
            ExpiresAtUtc = hold.ExpiresAtUtc
        };
    }

    // One transaction: the SAME appointment row moves to the new occurrence
    public async Task<ConfirmResultDto> ConfirmAsync(Guid holdId, string patientId)
    {
        await using var tx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        var utcNow = DateTimeOffset.UtcNow;
        var nowCairo = CairoTime.Now();

        var hold = await _context.BookingHolds
            .FirstOrDefaultAsync(h => h.BookingHoldId == holdId
                                      && h.PatientId == patientId
                                      && h.Purpose == BookingHoldPurpose.Reschedule
                                      && h.OriginalAppointmentId != null);

        if (hold is null || hold.ExpiresAtUtc <= utcNow)
            return FailConfirm("Your booking hold has expired. Please choose a shift again.");

        var appointment = await _context.Appointments
            .FirstOrDefaultAsync(a => a.AppointmentId == hold.OriginalAppointmentId && a.PatientId == patientId);

        if (appointment is null || appointment.Status != AppointmentStatus.Confirmed)
            return FailConfirm("The original appointment is no longer active.");

        var oldOccurrence = await BookingTargets.DescribeAsync(
            _context, appointment.ShiftId, appointment.AdditionalShiftId, appointment.AppointmentDate);
        if (oldOccurrence is null || oldOccurrence.HasStarted(nowCairo))
            return FailConfirm("Changing the appointment is only possible before the shift starts.");

        // recheck the target: it may have been deactivated, blocked or covered by a vacation after the hold
        var (occurrence, _) = await BookingTargets.LoadBookableAsync(
            _context, hold.AdditionalShiftId ?? hold.ShiftId!.Value, hold.AdditionalShiftId.HasValue, hold.AppointmentDate);

        if (occurrence is null || occurrence.DoctorId != appointment.DoctorId)
            return FailConfirm("The doctor is no longer available on this day. Please choose another day.");

        if (occurrence.HasStarted(nowCairo))
            return FailConfirm("This shift has already started. Please choose another one.");

        var duplicate = await _context.Appointments.AnyAsync(a =>
            a.AppointmentId != appointment.AppointmentId
            && a.PatientId == patientId
            && a.DoctorId == occurrence.DoctorId
            && a.AppointmentDate == hold.AppointmentDate
            && a.Status != AppointmentStatus.Cancelled);

        if (duplicate)
            return FailConfirm("You already have a booking with this doctor on this day.");

        // seats: appointments + the other unexpired holds (this hold becomes the seat)
        var confirmed = await BookingTargets.AppointmentsOf(_context, occurrence)
            .CountAsync(a => a.AppointmentId != appointment.AppointmentId);
        var otherHolds = await BookingTargets.ActiveHoldsOf(_context, occurrence, utcNow)
            .CountAsync(h => h.BookingHoldId != hold.BookingHoldId);

        if (confirmed + otherHolds >= occurrence.MaxPatients)
            return FailConfirm("This shift is full.");

        var patientName = await _context.Users
            .Where(u => u.Id == patientId)
            .Select(u => u.FullName)
            .FirstOrDefaultAsync() ?? "A patient";
        var timeRange = $"{occurrence.StartTime:h:mm tt} - {occurrence.EndTime:h:mm tt}";

        try
        {
            // 1) the same row and the same AppointmentId get the new target, date, booking time and current fee
            appointment.ShiftId = occurrence.ShiftId;                     // exactly one target (XOR)
            appointment.AdditionalShiftId = occurrence.AdditionalShiftId;
            appointment.AppointmentDate = hold.AppointmentDate;
            appointment.BookedAtUtc = utcNow;
            appointment.VisitFee = occurrence.VisitFee;

            _context.BookingHolds.Remove(hold);

            // 2) the old time no longer exists: physically delete ALL its reminders (any status)
            //    and ALL its notifications (patient's and doctor's) - the only allowed physical delete
            var oldReminders = await _context.Reminders
                .Where(r => r.AppointmentId == appointment.AppointmentId)
                .ToListAsync();
            _context.Reminders.RemoveRange(oldReminders);
            await _notifications.DeleteAppointmentNotificationsAsync(appointment.AppointmentId, saveChanges: false);

            // saved first, so the new reminder doesn't meet the old one in the unique index
            await _context.SaveChangesAsync();

            // 3) a new AppointmentConfirmed for the patient and the doctor, and a new reminder
            await _notifications.CreateAsync(new CreateNotificationDto
            {
                UserId = patientId,
                EventType = NotificationEventType.AppointmentConfirmed,
                Title = "Appointment rescheduled",
                Body = $"Your appointment with Dr. {occurrence.DoctorName} has been rescheduled to {hold.AppointmentDate:yyyy-MM-dd} ({timeRange}) at {occurrence.LocationName}.",
                AppointmentId = appointment.AppointmentId
            }, saveChanges: false);

            await _notifications.CreateAsync(new CreateNotificationDto
            {
                UserId = occurrence.DoctorId,
                EventType = NotificationEventType.AppointmentConfirmed,
                Title = "Appointment rescheduled",
                Body = $"{patientName} rescheduled their appointment to {hold.AppointmentDate:yyyy-MM-dd} ({timeRange}) at {occurrence.LocationName}.",
                AppointmentId = appointment.AppointmentId
            }, saveChanges: false);

            var newStartUtc = CairoTime.ToUtc(hold.AppointmentDate, occurrence.StartTime);
            await _reminders.ScheduleAppointmentReminderAsync(
                appointment.AppointmentId,
                patientId,
                newStartUtc,
                utcNow,
                saveChanges: false);

            await _context.SaveChangesAsync();
            await tx.CommitAsync();

            return new ConfirmResultDto { Success = true, AppointmentId = appointment.AppointmentId };
        }
        catch (DbUpdateException)
        {
            return FailConfirm("We could not complete the change. Please try again.");
        }
    }

    private static HoldResultDto Fail(string message) =>
        new() { Success = false, Error = message };

    private static ConfirmResultDto FailConfirm(string message) =>
        new() { Success = false, Error = message };
}
