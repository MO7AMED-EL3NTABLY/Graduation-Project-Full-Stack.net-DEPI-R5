using System.Data;
using Microsoft.EntityFrameworkCore;
using MVC.BLL.DTOs;
using MVC.BLL.DTOs.Notifications;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Entities.Booking;
using MVC.DAL.Enums;

namespace MVC.BLL.Services;

public class RescheduleService : IRescheduleService
{
    private const int HoldMinutes = 2;
    private const int MaxDaysAhead = 7;
    private static readonly TimeSpan ChangeWindow = TimeSpan.FromHours(6);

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
                        && x.Status == AppointmentStatus.Confirmed
                        && x.ShiftId != null)
            .Select(x => new
            {
                x.AppointmentId,
                x.DoctorId,
                x.ShiftId,
                x.AppointmentDate,
                DoctorLocationId = x.Shift!.DoctorLocationId,
                LocationName = x.Shift!.DoctorLocation.Location.Name,
                StartTime = x.Shift!.StartTime,
                EndTime = x.Shift!.EndTime
            })
            .FirstOrDefaultAsync();

        if (a is null) return null;

        var start = CairoTime.At(a.AppointmentDate, a.StartTime);

        return new RescheduleContextDto
        {
            AppointmentId = a.AppointmentId,
            DoctorId = a.DoctorId,
            DoctorLocationId = a.DoctorLocationId,
            ShiftId = a.ShiftId!.Value,
            LocationName = a.LocationName,
            Date = a.AppointmentDate,
            StartTime = a.StartTime,
            EndTime = a.EndTime,
            CanReschedule = start - CairoTime.Now() >= ChangeWindow
        };
    }

    public async Task<HoldResultDto> CreateHoldAsync(string patientId, Guid appointmentId, Guid shiftId, DateOnly date)
    {
        var original = await _context.Appointments
            .AsNoTracking()
            .Where(a => a.AppointmentId == appointmentId
                        && a.PatientId == patientId
                        && a.Status == AppointmentStatus.Confirmed
                        && a.ShiftId != null)
            .Select(a => new
            {
                a.AppointmentId,
                a.DoctorId,
                a.ShiftId,
                a.AppointmentDate,
                StartTime = a.Shift!.StartTime
            })
            .FirstOrDefaultAsync();

        if (original is null)
            return Fail("Appointment not found.");

        var nowCairo = CairoTime.Now();
        if (CairoTime.At(original.AppointmentDate, original.StartTime) - nowCairo < ChangeWindow)
            return Fail("Changing the appointment is only possible up to 6 hours before the shift starts.");

        var today = DateOnly.FromDateTime(nowCairo.DateTime);
        var nowTime = TimeOnly.FromDateTime(nowCairo.DateTime);

        if (date < today || date > today.AddDays(MaxDaysAhead - 1))
            return Fail("This date is not available for booking.");

        if (original.ShiftId == shiftId && original.AppointmentDate == date)
            return Fail("Please choose a different day or shift.");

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

        if (shift.DoctorId != original.DoctorId)
            return Fail("You can only change the appointment with the same doctor.");

        if (!shift.Days.Contains(date.DayOfWeek))
            return Fail("The doctor does not work on this day.");

        // vacation, blocked shift, or special working hours on this date
        var times = await ScheduleRules.GetEffectiveTimesAsync(
            _context, shiftId, shift.DoctorId, date, shift.StartTime, shift.EndTime);

        if (times is null)
            return Fail("The doctor is not available on this day.");

        if (date == today && times.Value.End <= nowTime)
            return Fail("This shift has already ended.");

        // one active booking per patient, per doctor, per day (the appointment being changed does not count)
        var duplicate = await _context.Appointments.AnyAsync(a =>
            a.AppointmentId != original.AppointmentId
            && a.PatientId == patientId
            && a.DoctorId == shift.DoctorId
            && a.AppointmentDate == date
            && a.Status != AppointmentStatus.Cancelled);

        if (duplicate)
            return Fail("You already have a booking with this doctor on this day.");

        await using var tx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        var utcNow = DateTimeOffset.UtcNow;

        // remove this patient's old holds and any hold that already expired
        var oldHolds = await _context.BookingHolds
            .Where(h => h.PatientId == patientId || h.ExpiresAtUtc <= utcNow)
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
                        && h.ShiftId != null
                        && h.OriginalAppointmentId != null)
            .Select(h => new
            {
                h.BookingHoldId,
                h.ShiftId,
                h.AppointmentDate,
                h.CreatedAtUtc,
                h.ExpiresAtUtc,
                OriginalAppointmentId = h.OriginalAppointmentId!.Value,
                DoctorId = h.Shift!.DoctorLocation.DoctorId,
                DoctorName = h.Shift!.DoctorLocation.Doctor.User.FullName,
                DoctorLocationId = h.Shift!.DoctorLocationId,
                NewLocationName = h.Shift!.DoctorLocation.Location.Name,
                NewStart = h.Shift!.StartTime,
                NewEnd = h.Shift!.EndTime,
                VisitFee = h.Shift!.DoctorLocation.VisitFee,
                OldDate = h.OriginalAppointment!.AppointmentDate,
                OldStart = h.OriginalAppointment!.Shift!.StartTime,
                OldEnd = h.OriginalAppointment!.Shift!.EndTime,
                OldLocationName = h.OriginalAppointment!.Shift!.DoctorLocation.Location.Name
            })
            .FirstOrDefaultAsync();

        if (hold is null) return null;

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

        return new RescheduleSummaryDto
        {
            HoldId = hold.BookingHoldId,
            OriginalAppointmentId = hold.OriginalAppointmentId,
            DoctorId = hold.DoctorId,
            DoctorName = hold.DoctorName,
            DoctorLocationId = hold.DoctorLocationId,
            OldLocationName = hold.OldLocationName,
            OldDate = hold.OldDate,
            OldStartTime = hold.OldStart,
            OldEndTime = hold.OldEnd,
            NewLocationName = hold.NewLocationName,
            NewDate = hold.AppointmentDate,
            NewStartTime = hold.NewStart,
            NewEndTime = hold.NewEnd,
            VisitFee = hold.VisitFee,
            TurnNumber = appointmentsBefore + holdsBefore + 1,
            ExpiresAtUtc = hold.ExpiresAtUtc
        };
    }

    // One transaction: the old appointment is cancelled and the new one is created
    public async Task<ConfirmResultDto> ConfirmAsync(Guid holdId, string patientId)
    {
        await using var tx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        var utcNow = DateTimeOffset.UtcNow;

        var hold = await _context.BookingHolds
            .Include(h => h.Shift).ThenInclude(s => s!.DoctorLocation).ThenInclude(dl => dl.Location)
            .Include(h => h.Shift).ThenInclude(s => s!.DoctorLocation).ThenInclude(dl => dl.Doctor).ThenInclude(d => d.User)
            .FirstOrDefaultAsync(h => h.BookingHoldId == holdId
                                      && h.PatientId == patientId
                                      && h.Purpose == BookingHoldPurpose.Reschedule
                                      && h.ShiftId != null
                                      && h.OriginalAppointmentId != null);

        if (hold is null || hold.ExpiresAtUtc <= utcNow)
            return FailConfirm("Your booking hold has expired. Please choose a shift again.");

        var original = await _context.Appointments
            .Include(a => a.Shift)
            .FirstOrDefaultAsync(a => a.AppointmentId == hold.OriginalAppointmentId && a.PatientId == patientId);

        if (original is null || original.Status != AppointmentStatus.Confirmed || original.Shift is null)
            return FailConfirm("The original appointment is no longer active.");

        if (CairoTime.At(original.AppointmentDate, original.Shift.StartTime) - CairoTime.Now() < ChangeWindow)
            return FailConfirm("Changing the appointment is only possible up to 6 hours before the shift starts.");

        var shift = hold.Shift!;
        var doctorId = shift.DoctorLocation.DoctorId;

        // the doctor may have gone on vacation, or blocked the shift, after the hold was created
        var times = await ScheduleRules.GetEffectiveTimesAsync(
            _context, shift.ShiftId, doctorId, hold.AppointmentDate, shift.StartTime, shift.EndTime);

        if (times is null)
            return FailConfirm("The doctor is no longer available on this day. Please choose another day.");

        var duplicate = await _context.Appointments.AnyAsync(a =>
            a.AppointmentId != original.AppointmentId
            && a.PatientId == patientId
            && a.DoctorId == doctorId
            && a.AppointmentDate == hold.AppointmentDate
            && a.Status != AppointmentStatus.Cancelled);

        if (duplicate)
            return FailConfirm("You already have a booking with this doctor on this day.");

        var confirmed = await _context.Appointments.CountAsync(a =>
            a.ShiftId == hold.ShiftId
            && a.AppointmentDate == hold.AppointmentDate
            && a.Status != AppointmentStatus.Cancelled);

        if (confirmed >= shift.MaxPatients)
            return FailConfirm("This shift is full.");

        var patientName = await _context.Users
            .Where(u => u.Id == patientId)
            .Select(u => u.FullName)
            .FirstOrDefaultAsync() ?? "A patient";
        var doctorName = shift.DoctorLocation.Doctor.User.FullName;
        var locationName = shift.DoctorLocation.Location.Name;
        var timeRange = $"{times.Value.Start:h:mm tt} - {times.Value.End:h:mm tt}";

        try
        {
            // 1) cancel the old appointment first (keeps the unique index on patient + doctor + day happy)
            original.Status = AppointmentStatus.Cancelled;
            original.CancelledAtUtc = utcNow;
            original.CancelledByUserId = patientId;
            original.CancellationReason = "Rescheduled by the patient";
            await _context.SaveChangesAsync();

            // Clean up old appointment's reminders and notifications
            await _reminders.CancelAppointmentReminderAsync(original.AppointmentId, saveChanges: false);
            await _notifications.DeleteAppointmentNotificationsAsync(original.AppointmentId, saveChanges: false);

            // 2) create the new one and delete the hold
            var appointment = new Appointment
            {
                AppointmentId = Guid.NewGuid(),
                PatientId = patientId,
                DoctorId = doctorId,
                ShiftId = hold.ShiftId,
                AdditionalShiftId = null,
                AppointmentDate = hold.AppointmentDate,
                VisitFee = shift.DoctorLocation.VisitFee,   // copied at confirmation time
                Status = AppointmentStatus.Confirmed,
                BookedAtUtc = utcNow
            };

            _context.Appointments.Add(appointment);
            _context.BookingHolds.Remove(hold);
            await _context.SaveChangesAsync();

            // 3) Notify patient & doctor, and schedule the new reminder
            await _notifications.CreateAsync(new CreateNotificationDto
            {
                UserId = patientId,
                EventType = NotificationEventType.AppointmentConfirmed,
                Title = "Appointment rescheduled",
                Body = $"Your appointment with Dr. {doctorName} has been rescheduled to {hold.AppointmentDate:yyyy-MM-dd} ({timeRange}) at {locationName}.",
                AppointmentId = appointment.AppointmentId
            }, saveChanges: false);

            await _notifications.CreateAsync(new CreateNotificationDto
            {
                UserId = doctorId,
                EventType = NotificationEventType.AppointmentConfirmed,
                Title = "Appointment rescheduled",
                Body = $"{patientName} rescheduled their appointment to {hold.AppointmentDate:yyyy-MM-dd} ({timeRange}) at {locationName}.",
                AppointmentId = appointment.AppointmentId
            }, saveChanges: false);

            var newStartUtc = CairoTime.ToUtc(hold.AppointmentDate, times.Value.Start);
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