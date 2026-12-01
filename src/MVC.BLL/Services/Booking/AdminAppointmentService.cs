using Microsoft.EntityFrameworkCore;
using MVC.BLL.DTOs;
using MVC.BLL.DTOs.Booking;
using MVC.BLL.DTOs.Notifications;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Enums;

namespace MVC.BLL.Services.Booking;

public class AdminAppointmentService : IAdminAppointmentService
{
    private readonly MediCareDbContext _context;
    private readonly INotificationService _notifications;
    private readonly IReminderService _reminders;

    public AdminAppointmentService(
        MediCareDbContext context,
        INotificationService notifications,
        IReminderService reminders)
    {
        _context = context;
        _notifications = notifications;
        _reminders = reminders;
    }

    public async Task<AdminAppointmentsResultDto> SearchAsync(AdminAppointmentFilterDto filter)
    {
        var page = filter.Page < 1 ? 1 : filter.Page;
        var pageSize = filter.PageSize is < 1 or > 100 ? 15 : filter.PageSize;

        var query = _context.Appointments
            .AsNoTracking()
            .Where(a => a.ShiftId != null || a.AdditionalShiftId != null);

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim();
            query = query.Where(a => a.Patient.User.FullName.Contains(term)
                                     || a.Doctor.User.FullName.Contains(term));
        }

        if (filter.Date.HasValue)
            query = query.Where(a => a.AppointmentDate == filter.Date.Value);

        // counters per status (before the status filter, so they stay visible)
        var counts = await query
            .GroupBy(a => a.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync();

        if (filter.Status.HasValue)
            query = query.Where(a => a.Status == filter.Status.Value);

        var total = await query.CountAsync();

        var items = await query
            .OrderByDescending(a => a.AppointmentDate)
            .ThenByDescending(a => a.BookedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new AdminAppointmentItemDto
            {
                AppointmentId = a.AppointmentId,
                PatientName = a.Patient.User.FullName,
                DoctorName = a.Doctor.User.FullName,
                LocationName = a.Shift != null
                    ? a.Shift.DoctorLocation.Location.Name
                    : a.AdditionalShift!.DoctorLocation.Location.Name,
                Date = a.AppointmentDate,
                StartTime = a.Shift != null ? a.Shift.StartTime : a.AdditionalShift!.StartTime,
                EndTime = a.Shift != null ? a.Shift.EndTime : a.AdditionalShift!.EndTime,
                VisitFee = a.VisitFee,
                Status = a.Status,
                CancellationReason = a.CancellationReason,
                TurnNumber = a.Status == AppointmentStatus.Cancelled
                    ? 0
                    : _context.Appointments.Count(x =>
                          ((a.ShiftId != null && x.ShiftId == a.ShiftId)
                           || (a.AdditionalShiftId != null && x.AdditionalShiftId == a.AdditionalShiftId))
                          && x.AppointmentDate == a.AppointmentDate
                          && x.Status != AppointmentStatus.Cancelled
                          && x.BookedAtUtc < a.BookedAtUtc) + 1
            })
            .ToListAsync();

        // special working hours replace the weekly shift's times on their date
        var ids = items.Select(i => i.AppointmentId).ToList();
        var specialHours = await _context.Appointments
            .AsNoTracking()
            .Where(a => ids.Contains(a.AppointmentId) && a.ShiftId != null)
            .SelectMany(a => a.Shift!.ShiftExceptions
                .Where(e => e.ExceptionDate == a.AppointmentDate
                            && e.ExceptionType == ShiftExceptionType.SpecialWorkingHours
                            && e.StartTime != null && e.EndTime != null)
                .Select(e => new { a.AppointmentId, Start = e.StartTime!.Value, End = e.EndTime!.Value }))
            .ToListAsync();

        foreach (var special in specialHours)
        {
            var item = items.First(i => i.AppointmentId == special.AppointmentId);
            item.StartTime = special.Start;
            item.EndTime = special.End;
        }

        int CountOf(AppointmentStatus s) => counts.FirstOrDefault(c => c.Status == s)?.Count ?? 0;

        return new AdminAppointmentsResultDto
        {
            Items = new PagedResult<AdminAppointmentItemDto>
            {
                Items = items,
                TotalCount = total,
                Page = page,
                PageSize = pageSize
            },
            Confirmed = CountOf(AppointmentStatus.Confirmed),
            Completed = CountOf(AppointmentStatus.Completed),
            Cancelled = CountOf(AppointmentStatus.Cancelled),
            Missed = CountOf(AppointmentStatus.Missed)
        };
    }

    public async Task<CancelResultDto> CancelAsync(Guid appointmentId, string adminUserId, string? reason)
    {
        var appointment = await _context.Appointments
            .Include(a => a.Shift).ThenInclude(s => s!.DoctorLocation).ThenInclude(dl => dl.Location)
            .Include(a => a.AdditionalShift).ThenInclude(s => s!.DoctorLocation).ThenInclude(dl => dl.Location)
            .Include(a => a.Doctor).ThenInclude(d => d.User)
            .Include(a => a.Patient).ThenInclude(p => p.User)
            .FirstOrDefaultAsync(a => a.AppointmentId == appointmentId);

        if (appointment is null)
            return new CancelResultDto { Success = false, Error = "Appointment not found." };

        if (appointment.Status != AppointmentStatus.Confirmed)
            return new CancelResultDto { Success = false, Error = "Only confirmed appointments can be cancelled." };

        var trimmedReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (trimmedReason is not null && trimmedReason.Length > 500)
            trimmedReason = trimmedReason[..500];

        appointment.Status = AppointmentStatus.Cancelled;
        appointment.CancelledAtUtc = DateTimeOffset.UtcNow;
        appointment.CancelledByUserId = adminUserId;
        appointment.CancellationReason = trimmedReason;

        var locationName = appointment.Shift?.DoctorLocation.Location.Name
            ?? appointment.AdditionalShift?.DoctorLocation.Location.Name
            ?? "the clinic";
        var reasonSuffix = trimmedReason is not null ? $" Reason: {trimmedReason}" : "";

        await _reminders.CancelAppointmentReminderAsync(appointment.AppointmentId, saveChanges: false);

        // Notify patient
        await _notifications.CreateAsync(new CreateNotificationDto
        {
            UserId = appointment.PatientId,
            EventType = NotificationEventType.AppointmentCancelled,
            Title = "Appointment cancelled",
            Body = $"Your appointment with Dr. {appointment.Doctor.User.FullName} at {locationName} on {appointment.AppointmentDate:yyyy-MM-dd} was cancelled by administration.{reasonSuffix}",
            AppointmentId = appointment.AppointmentId
        }, saveChanges: false);

        // Notify doctor (Spec Section 10.1)
        await _notifications.CreateAsync(new CreateNotificationDto
        {
            UserId = appointment.DoctorId,
            EventType = NotificationEventType.AppointmentCancelled,
            Title = "Appointment cancelled by admin",
            Body = $"{appointment.Patient.User.FullName}'s appointment at {locationName} on {appointment.AppointmentDate:yyyy-MM-dd} was cancelled by administration.{reasonSuffix}",
            AppointmentId = appointment.AppointmentId
        }, saveChanges: false);

        await _context.SaveChangesAsync();
        return new CancelResultDto { Success = true };
    }
}