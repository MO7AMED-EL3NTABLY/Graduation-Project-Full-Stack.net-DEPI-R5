using Microsoft.EntityFrameworkCore;
using MVC.BLL.DTOs;
using MVC.BLL.DTOs.Booking;
using MVC.BLL.DTOs.Notifications;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Enums;

namespace MVC.BLL.Services.Booking;

public class MyAppointmentsService : IMyAppointmentsService
{
    private readonly MediCareDbContext _context;
    private readonly INotificationService _notifications;
    private readonly IReminderService _reminders;

    public MyAppointmentsService(
        MediCareDbContext context,
        INotificationService notifications,
        IReminderService reminders)
    {
        _context = context;
        _notifications = notifications;
        _reminders = reminders;
    }

    public async Task<IReadOnlyList<MyAppointmentDto>> GetMyAppointmentsAsync(string patientId, bool upcoming)
    {
        // weekly and extra shifts (exactly one of ShiftId / AdditionalShiftId is set)
        var rows = await _context.Appointments
            .AsNoTracking()
            .Where(a => a.PatientId == patientId)
            .Select(a => new
            {
                a.AppointmentId,
                a.DoctorId,
                a.ShiftId,
                a.AppointmentDate,
                a.Status,
                DoctorName = a.Doctor.User.FullName,
                SpecialtyName = a.Doctor.Specialty.NameEn,
                LocationName = a.Shift != null
                    ? a.Shift.DoctorLocation.Location.Name
                    : a.AdditionalShift!.DoctorLocation.Location.Name,
                StartTime = a.Shift != null ? a.Shift.StartTime : a.AdditionalShift!.StartTime,
                EndTime = a.Shift != null ? a.Shift.EndTime : a.AdditionalShift!.EndTime,
                // turn = active appointments booked before you in the same occurrence + 1
                TurnNumber = _context.Appointments.Count(x =>
                                 ((a.ShiftId != null && x.ShiftId == a.ShiftId)
                                  || (a.AdditionalShiftId != null && x.AdditionalShiftId == a.AdditionalShiftId))
                                 && x.AppointmentDate == a.AppointmentDate
                                 && x.Status != AppointmentStatus.Cancelled
                                 && x.BookedAtUtc < a.BookedAtUtc) + 1
            })
            .ToListAsync();

        // special working hours replace the weekly shift's times on their date
        var shiftIds = rows.Where(r => r.ShiftId != null).Select(r => r.ShiftId!.Value).Distinct().ToList();
        var specialHours = await _context.ShiftExceptions
            .AsNoTracking()
            .Where(e => shiftIds.Contains(e.ShiftId)
                        && e.ExceptionType == ShiftExceptionType.SpecialWorkingHours
                        && e.StartTime != null && e.EndTime != null)
            .Select(e => new { e.ShiftId, e.ExceptionDate, Start = e.StartTime!.Value, End = e.EndTime!.Value })
            .ToListAsync();

        var now = CairoTime.Now();

        var items = rows.Select(r =>
        {
            var special = r.ShiftId is null
                ? null
                : specialHours.FirstOrDefault(e => e.ShiftId == r.ShiftId && e.ExceptionDate == r.AppointmentDate);
            var startTime = special?.Start ?? r.StartTime;
            var endTime = special?.End ?? r.EndTime;

            var start = CairoTime.At(r.AppointmentDate, startTime);
            var end = CairoTime.At(r.AppointmentDate, endTime);
            var isUpcoming = r.Status == AppointmentStatus.Confirmed && end > now;

            return new
            {
                IsUpcoming = isUpcoming,
                Start = start,
                Dto = new MyAppointmentDto
                {
                    AppointmentId = r.AppointmentId,
                    DoctorId = r.DoctorId,
                    DoctorName = r.DoctorName,
                    SpecialtyName = r.SpecialtyName,
                    LocationName = r.LocationName,
                    Date = r.AppointmentDate,
                    StartTime = startTime,
                    EndTime = endTime,
                    TurnNumber = r.TurnNumber,
                    Status = r.Status,
                    // Spec §7.5: the patient may cancel only before the shift starts
                    CanCancel = r.Status == AppointmentStatus.Confirmed && start > now
                }
            };
        });

        var filtered = items.Where(i => i.IsUpcoming == upcoming);

        return (upcoming
                ? filtered.OrderBy(i => i.Start)
                : filtered.OrderByDescending(i => i.Start))
            .Select(i => i.Dto)
            .ToList();
    }

    public async Task<CancelResultDto> CancelAsync(Guid appointmentId, string patientId)
    {
        // the patient can only cancel his own appointment
        var appointment = await _context.Appointments
            .Include(a => a.Patient).ThenInclude(p => p.User)
            .FirstOrDefaultAsync(a => a.AppointmentId == appointmentId && a.PatientId == patientId);

        if (appointment is null)
            return Fail("Appointment not found.");

        if (appointment.Status != AppointmentStatus.Confirmed)
            return Fail("Only confirmed appointments can be cancelled.");

        var occurrence = await BookingTargets.DescribeAsync(
            _context, appointment.ShiftId, appointment.AdditionalShiftId, appointment.AppointmentDate);
        if (occurrence is null)
            return Fail("Appointment not found.");

        // Spec §7.5 / Schema: allowed only before the shift starts (special working hours included)
        if (occurrence.HasStarted(CairoTime.Now()))
            return Fail("Cancelling is only possible before the shift starts.");

        appointment.Status = AppointmentStatus.Cancelled;
        appointment.CancelledAtUtc = DateTimeOffset.UtcNow;
        appointment.CancelledByUserId = patientId;

        var patientName = appointment.Patient.User.FullName;

        // Cancel scheduled appointment reminder
        await _reminders.CancelAppointmentReminderAsync(appointment.AppointmentId, saveChanges: false);

        // Notify patient
        await _notifications.CreateAsync(new CreateNotificationDto
        {
            UserId = patientId,
            EventType = NotificationEventType.AppointmentCancelled,
            Title = "Appointment cancelled",
            Body = $"Your appointment with Dr. {occurrence.DoctorName} at {occurrence.LocationName} on {appointment.AppointmentDate:yyyy-MM-dd} has been cancelled.",
            AppointmentId = appointment.AppointmentId
        }, saveChanges: false);

        // Notify doctor
        await _notifications.CreateAsync(new CreateNotificationDto
        {
            UserId = appointment.DoctorId,
            EventType = NotificationEventType.AppointmentCancelled,
            Title = "Appointment cancelled by patient",
            Body = $"{patientName} cancelled their appointment at {occurrence.LocationName} on {appointment.AppointmentDate:yyyy-MM-dd}.",
            AppointmentId = appointment.AppointmentId
        }, saveChanges: false);

        await _context.SaveChangesAsync();

        return new CancelResultDto { Success = true };
    }

    private static CancelResultDto Fail(string message) =>
        new() { Success = false, Error = message };
}
