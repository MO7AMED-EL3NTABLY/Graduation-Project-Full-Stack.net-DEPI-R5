using System.Data;
using Microsoft.EntityFrameworkCore;
using MVC.BLL.DTOs;
using MVC.BLL.DTOs.Notifications;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Entities.Booking;
using MVC.DAL.Enums;

namespace MVC.BLL.Services;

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
            .Include(h => h.Shift).ThenInclude(s => s!.DoctorLocation).ThenInclude(dl => dl.Location)
            .Include(h => h.Shift).ThenInclude(s => s!.DoctorLocation).ThenInclude(dl => dl.Doctor).ThenInclude(d => d.User)
            .FirstOrDefaultAsync(h => h.BookingHoldId == holdId
                                      && h.PatientId == patientId
                                      && h.Purpose == BookingHoldPurpose.NewBooking
                                      && h.ShiftId != null);

        if (hold is null || hold.ExpiresAtUtc <= utcNow)
            return Fail("Your booking hold has expired. Please choose a shift again.");

        var shift = hold.Shift!;
        var doctorId = shift.DoctorLocation.DoctorId;

        // the doctor may have gone on vacation, or blocked the shift, after the hold was created
        var times = await ScheduleRules.GetEffectiveTimesAsync(
            _context, shift.ShiftId, doctorId, hold.AppointmentDate, shift.StartTime, shift.EndTime);

        if (times is null)
            return Fail("The doctor is no longer available on this day. Please choose another day.");

        // one active booking per patient, per doctor, per day
        var duplicate = await _context.Appointments.AnyAsync(a =>
            a.PatientId == patientId
            && a.DoctorId == doctorId
            && a.AppointmentDate == hold.AppointmentDate
            && a.Status != AppointmentStatus.Cancelled);

        if (duplicate)
            return Fail("You already have a booking with this doctor on this day.");

        var confirmed = await _context.Appointments.CountAsync(a =>
            a.ShiftId == hold.ShiftId
            && a.AppointmentDate == hold.AppointmentDate
            && a.Status != AppointmentStatus.Cancelled);

        if (confirmed >= shift.MaxPatients)
            return Fail("This shift is full.");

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

        var patientName = await _context.Users
            .Where(u => u.Id == patientId)
            .Select(u => u.FullName)
            .FirstOrDefaultAsync() ?? "A patient";
        var doctorName = shift.DoctorLocation.Doctor.User.FullName;
        var locationName = shift.DoctorLocation.Location.Name;
        var timeRange = $"{times.Value.Start:h:mm tt} - {times.Value.End:h:mm tt}";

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
                Body = $"Your appointment with Dr. {doctorName} at {locationName} on {hold.AppointmentDate:yyyy-MM-dd} ({timeRange}) is confirmed.",
                AppointmentId = appointment.AppointmentId
            }, saveChanges: false);

            // Notify doctor
            await _notifications.CreateAsync(new CreateNotificationDto
            {
                UserId = doctorId,
                EventType = NotificationEventType.AppointmentConfirmed,
                Title = "New appointment booked",
                Body = $"{patientName} booked an appointment at {locationName} on {hold.AppointmentDate:yyyy-MM-dd} ({timeRange}).",
                AppointmentId = appointment.AppointmentId
            }, saveChanges: false);

            // Schedule 24h (or immediate) reminder for the patient
            var appointmentStartUtc = CairoTime.ToUtc(hold.AppointmentDate, times.Value.Start);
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
            .Where(x => x.AppointmentId == appointmentId && x.PatientId == patientId && x.ShiftId != null)
            .Select(x => new
            {
                x.AppointmentId,
                x.DoctorId,
                x.ShiftId,
                x.AppointmentDate,
                x.VisitFee,
                x.BookedAtUtc,
                DoctorName = x.Doctor.User.FullName,
                LocationName = x.Shift!.DoctorLocation.Location.Name,
                StartTime = x.Shift!.StartTime,
                EndTime = x.Shift!.EndTime
            })
            .FirstOrDefaultAsync();

        if (a is null) return null;

        // show the special working hours of that day if there are any
        var times = await ScheduleRules.GetEffectiveTimesAsync(
            _context, a.ShiftId!.Value, a.DoctorId, a.AppointmentDate, a.StartTime, a.EndTime);

        // turn number = active appointments booked before you in the same shift and day + 1
        var before = await _context.Appointments.CountAsync(x =>
            x.ShiftId == a.ShiftId
            && x.AppointmentDate == a.AppointmentDate
            && x.Status != AppointmentStatus.Cancelled
            && x.BookedAtUtc < a.BookedAtUtc);

        return new AppointmentConfirmationDto
        {
            AppointmentId = a.AppointmentId,
            DoctorName = a.DoctorName,
            LocationName = a.LocationName,
            Date = a.AppointmentDate,
            StartTime = times?.Start ?? a.StartTime,
            EndTime = times?.End ?? a.EndTime,
            VisitFee = a.VisitFee,
            TurnNumber = before + 1
        };
    }

    private static ConfirmResultDto Fail(string message) =>
        new() { Success = false, Error = message };
}