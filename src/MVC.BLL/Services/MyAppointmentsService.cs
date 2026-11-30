using Microsoft.EntityFrameworkCore;
using MVC.BLL.DTOs;
using MVC.BLL.DTOs.Notifications;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Enums;

namespace MVC.BLL.Services;

public class MyAppointmentsService : IMyAppointmentsService
{
    private static readonly TimeSpan CancelWindow = TimeSpan.FromHours(6);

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
        var rows = await _context.Appointments
            .AsNoTracking()
            .Where(a => a.PatientId == patientId && a.ShiftId != null)
            .Select(a => new
            {
                a.AppointmentId,
                a.DoctorId,
                a.AppointmentDate,
                a.Status,
                DoctorName = a.Doctor.User.FullName,
                SpecialtyName = a.Doctor.Specialty.NameEn,
                LocationName = a.Shift!.DoctorLocation.Location.Name,
                StartTime = a.Shift!.StartTime,
                EndTime = a.Shift!.EndTime,
                // turn = active appointments booked before you in the same shift and day + 1
                TurnNumber = _context.Appointments.Count(x =>
                                 x.ShiftId == a.ShiftId
                                 && x.AppointmentDate == a.AppointmentDate
                                 && x.Status != AppointmentStatus.Cancelled
                                 && x.BookedAtUtc < a.BookedAtUtc) + 1
            })
            .ToListAsync();

        var now = CairoTime.Now();

        var items = rows.Select(r =>
        {
            var start = CairoTime.At(r.AppointmentDate, r.StartTime);
            var end = CairoTime.At(r.AppointmentDate, r.EndTime);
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
                    StartTime = r.StartTime,
                    EndTime = r.EndTime,
                    TurnNumber = r.TurnNumber,
                    Status = r.Status,
                    CanCancel = r.Status == AppointmentStatus.Confirmed && (start - now) >= CancelWindow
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
            .Include(a => a.Shift).ThenInclude(s => s!.DoctorLocation).ThenInclude(dl => dl.Location)
            .Include(a => a.Doctor).ThenInclude(d => d.User)
            .Include(a => a.Patient).ThenInclude(p => p.User)
            .FirstOrDefaultAsync(a => a.AppointmentId == appointmentId && a.PatientId == patientId);

        if (appointment is null)
            return Fail("Appointment not found.");

        if (appointment.Status != AppointmentStatus.Confirmed)
            return Fail("Only confirmed appointments can be cancelled.");

        if (appointment.Shift is null)
            return Fail("This appointment cannot be cancelled here.");

        var start = CairoTime.At(appointment.AppointmentDate, appointment.Shift.StartTime);
        if (start - CairoTime.Now() < CancelWindow)
            return Fail("Free cancellation is only possible up to 6 hours before the shift starts.");

        appointment.Status = AppointmentStatus.Cancelled;
        appointment.CancelledAtUtc = DateTimeOffset.UtcNow;
        appointment.CancelledByUserId = patientId;

        var doctorName = appointment.Doctor.User.FullName;
        var patientName = appointment.Patient.User.FullName;
        var locationName = appointment.Shift.DoctorLocation.Location.Name;

        // Cancel scheduled appointment reminder
        await _reminders.CancelAppointmentReminderAsync(appointment.AppointmentId, saveChanges: false);

        // Notify patient
        await _notifications.CreateAsync(new CreateNotificationDto
        {
            UserId = patientId,
            EventType = NotificationEventType.AppointmentCancelled,
            Title = "Appointment cancelled",
            Body = $"Your appointment with Dr. {doctorName} at {locationName} on {appointment.AppointmentDate:yyyy-MM-dd} has been cancelled.",
            AppointmentId = appointment.AppointmentId
        }, saveChanges: false);

        // Notify doctor
        await _notifications.CreateAsync(new CreateNotificationDto
        {
            UserId = appointment.DoctorId,
            EventType = NotificationEventType.AppointmentCancelled,
            Title = "Appointment cancelled by patient",
            Body = $"{patientName} cancelled their appointment at {locationName} on {appointment.AppointmentDate:yyyy-MM-dd}.",
            AppointmentId = appointment.AppointmentId
        }, saveChanges: false);

        await _context.SaveChangesAsync();

        return new CancelResultDto { Success = true };
    }

    private static CancelResultDto Fail(string message) =>
        new() { Success = false, Error = message };
}