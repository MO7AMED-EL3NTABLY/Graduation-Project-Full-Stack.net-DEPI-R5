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

public class AppointmentService : IAppointmentService
{
    private readonly MediCareDbContext _context;
    private readonly INotificationService _notifications;
    private readonly IReminderService _reminders;

    public AppointmentService(
        MediCareDbContext context,
        INotificationService notifications,
        IReminderService reminders)
    {
        _context = context;
        _notifications = notifications;
        _reminders = reminders;
    }

    public async Task<ConfirmResultDto> ConfirmHoldAsync(Guid holdId, string patientId)
    {
        await using var tx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        var utcNow = DateTimeOffset.UtcNow;

        // only a NewBooking hold can be confirmed here (a Reschedule hold has its own flow)
        var hold = await _context.BookingHolds
            .FirstOrDefaultAsync(h => h.BookingHoldId == holdId
                                      && h.PatientId == patientId
                                      && h.Purpose == BookingHoldPurpose.NewBooking);

        if (hold is null || hold.ExpiresAtUtc <= utcNow)
            return Fail("Your booking hold has expired. Please choose a shift again.");

        // recheck everything: the shift, location or doctor may have changed after the hold was created
        // (deactivated, vacation, blocked day ...)
        var isAdditional = hold.AdditionalShiftId.HasValue;
        var (occurrence, _) = await BookingTargets.LoadBookableAsync(
            _context, hold.AdditionalShiftId ?? hold.ShiftId!.Value, isAdditional, hold.AppointmentDate);

        if (occurrence is null)
            return Fail("The doctor is no longer available on this day. Please choose another day.");

        if (occurrence.HasEnded(CairoTime.Now()))
            return Fail("This shift has already ended.");

        var doctorId = occurrence.DoctorId;

        // one active booking per patient, per doctor, per day
        var duplicate = await _context.Appointments.AnyAsync(a =>
            a.PatientId == patientId
            && a.DoctorId == doctorId
            && a.AppointmentDate == hold.AppointmentDate
            && a.Status != AppointmentStatus.Cancelled);

        if (duplicate)
            return Fail("You already have a booking with this doctor on this day.");

        // seats: appointments + the other unexpired holds (this hold is the one being turned into a seat)
        var confirmed = await BookingTargets.AppointmentsOf(_context, occurrence).CountAsync();
        var otherHolds = await BookingTargets.ActiveHoldsOf(_context, occurrence, utcNow)
            .CountAsync(h => h.BookingHoldId != hold.BookingHoldId);

        if (confirmed + otherHolds >= occurrence.MaxPatients)
            return Fail("This shift is full.");

        var appointment = new Appointment
        {
            AppointmentId = Guid.NewGuid(),
            PatientId = patientId,
            DoctorId = doctorId,
            ShiftId = occurrence.ShiftId,                     // exactly one target (XOR)
            AdditionalShiftId = occurrence.AdditionalShiftId,
            AppointmentDate = hold.AppointmentDate,
            VisitFee = occurrence.VisitFee,                   // copied at confirmation time
            Status = AppointmentStatus.Confirmed,
            BookedAtUtc = utcNow
        };

        var patientName = await _context.Users
            .Where(u => u.Id == patientId)
            .Select(u => u.FullName)
            .FirstOrDefaultAsync() ?? "A patient";
        var timeRange = $"{occurrence.StartTime:h:mm tt} - {occurrence.EndTime:h:mm tt}";

        _context.Appointments.Add(appointment);
        _context.BookingHolds.Remove(hold);   // the hold row is deleted after confirmation

        try
        {
            await _context.SaveChangesAsync();

            // Notify patient
            await _notifications.CreateAsync(new CreateNotificationDto
            {
                UserId = patientId,
                EventType = NotificationEventType.AppointmentConfirmed,
                Title = "Appointment confirmed",
                Body = $"Your appointment with Dr. {occurrence.DoctorName} at {occurrence.LocationName} on {hold.AppointmentDate:yyyy-MM-dd} ({timeRange}) is confirmed.",
                AppointmentId = appointment.AppointmentId
            }, saveChanges: false);

            // Notify doctor
            await _notifications.CreateAsync(new CreateNotificationDto
            {
                UserId = doctorId,
                EventType = NotificationEventType.AppointmentConfirmed,
                Title = "New appointment booked",
                Body = $"{patientName} booked an appointment at {occurrence.LocationName} on {hold.AppointmentDate:yyyy-MM-dd} ({timeRange}).",
                AppointmentId = appointment.AppointmentId
            }, saveChanges: false);

            // Schedule 24h (or immediate) reminder for the patient
            var appointmentStartUtc = CairoTime.ToUtc(hold.AppointmentDate, occurrence.StartTime);
            await _reminders.ScheduleAppointmentReminderAsync(
                appointment.AppointmentId,
                patientId,
                appointmentStartUtc,
                utcNow,
                saveChanges: false);

            await _context.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (DbUpdateException)
        {
            return Fail("We could not complete the booking. Please try again.");
        }

        return new ConfirmResultDto { Success = true, AppointmentId = appointment.AppointmentId };
    }

    public async Task<AppointmentConfirmationDto?> GetConfirmationAsync(Guid appointmentId, string patientId)
    {
        var a = await _context.Appointments
            .AsNoTracking()
            .Where(x => x.AppointmentId == appointmentId && x.PatientId == patientId)
            .Select(x => new { x.AppointmentId, x.ShiftId, x.AdditionalShiftId, x.AppointmentDate, x.VisitFee, x.BookedAtUtc })
            .FirstOrDefaultAsync();

        if (a is null) return null;

        // weekly or extra shift, with the special working hours of that day if there are any
        var occurrence = await BookingTargets.DescribeAsync(_context, a.ShiftId, a.AdditionalShiftId, a.AppointmentDate);
        if (occurrence is null) return null;

        // turn number = active appointments booked before you in the same occurrence + 1
        var before = await BookingTargets.AppointmentsOf(_context, occurrence)
            .CountAsync(x => x.BookedAtUtc < a.BookedAtUtc);

        return new AppointmentConfirmationDto
        {
            AppointmentId = a.AppointmentId,
            DoctorName = occurrence.DoctorName,
            LocationName = occurrence.LocationName,
            Date = a.AppointmentDate,
            StartTime = occurrence.StartTime,
            EndTime = occurrence.EndTime,
            VisitFee = a.VisitFee,
            TurnNumber = before + 1
        };
    }

    private static ConfirmResultDto Fail(string message) =>
        new() { Success = false, Error = message };
}
