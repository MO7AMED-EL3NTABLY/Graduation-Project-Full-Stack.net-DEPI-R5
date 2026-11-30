using Microsoft.EntityFrameworkCore;
using MVC.BLL.Common;
using MVC.BLL.DTOs.Notifications;
using MVC.BLL.DTOs.Schedule;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Entities.Booking;
using MVC.DAL.Entities.Locations;
using MVC.DAL.Enums;

namespace MVC.BLL.Services.Schedule
{
    public class ShiftExceptionService : IShiftExceptionService
    {
        private const int MaxReasonLength = 500;

        private readonly MediCareDbContext _db;
        private readonly INotificationService _notifications;
        private readonly IReminderService _reminders;

        public ShiftExceptionService(MediCareDbContext db,
            INotificationService notifications, IReminderService reminders)
        {
            _db = db;
            _notifications = notifications;
            _reminders = reminders;
        }

        // Only today and later: old exceptions are history
        public Task<List<ShiftExceptionListItemDto>> GetAllAsync(string doctorId)
        {
            var today = DateOnly.FromDateTime(CairoNow());
            return OwnedBy(doctorId)
                .Where(e => e.ExceptionDate >= today)
                .OrderBy(e => e.ExceptionDate)
                .ThenBy(e => e.Shift.StartTime)
                .Select(e => new ShiftExceptionListItemDto
                {
                    ShiftExceptionId = e.ShiftExceptionId,
                    ClinicName = e.Shift.DoctorLocation.Location.Name,
                    ExceptionDate = e.ExceptionDate,
                    ExceptionType = e.ExceptionType,
                    ShiftStartTime = e.Shift.StartTime,
                    ShiftEndTime = e.Shift.EndTime,
                    StartTime = e.StartTime,
                    EndTime = e.EndTime,
                    Reason = e.Reason
                })
                .ToListAsync();
        }

        public async Task<ServiceResult> CreateAsync(string doctorId, ShiftExceptionInputDto input)
        {
            var shift = await _db.Shifts
                .Include(s => s.ShiftDays)
                .FirstOrDefaultAsync(s => s.ShiftId == input.ShiftId && !s.IsDeleted
                    && !s.DoctorLocation.IsDeleted && s.DoctorLocation.DoctorId == doctorId);
            if (shift is null)
                return ServiceResult.Fail("Shift not found.");

            if (!Enum.IsDefined(input.ExceptionType))
                return ServiceResult.Fail("Choose the exception type.");

            if (!shift.ShiftDays.Any(d => d.DayOfWeek == input.ExceptionDate.DayOfWeek))
                return ServiceResult.Fail("This shift doesn't run on that day.");

            // The usual shift must not have started yet
            if (input.ExceptionDate.ToDateTime(shift.StartTime) <= CairoNow())
                return ServiceResult.Fail("Choose a date and time in the future.");

            var reason = string.IsNullOrWhiteSpace(input.Reason) ? null : input.Reason.Trim();
            if (reason?.Length > MaxReasonLength)
                return ServiceResult.Fail("The reason is too long.");

            var exists = await _db.ShiftExceptions.AnyAsync(e =>
                e.ShiftId == input.ShiftId && e.ExceptionDate == input.ExceptionDate);
            if (exists)
                return ServiceResult.Fail("This shift already has an exception on that date.");

            var special = input.ExceptionType == ShiftExceptionType.SpecialWorkingHours;
            if (special)
            {
                if (input.StartTime is not TimeOnly start || input.EndTime is not TimeOnly end)
                    return ServiceResult.Fail("Enter the start and end time.");

                if (end <= start)
                    return ServiceResult.Fail("The end time must be after the start time.");

                if (input.ExceptionDate.ToDateTime(start) <= CairoNow())
                    return ServiceResult.Fail("Choose a date and time in the future.");

                if (await _db.VacationDays.AnyAsync(v => v.DoctorId == doctorId && v.StartDate <= input.ExceptionDate && input.ExceptionDate <= v.EndDate))
                    return ServiceResult.Fail("You are on vacation on that date.");

                if (await OverlapsAsync(doctorId, input.ExceptionDate, start, end, shift.ShiftId))
                    return ServiceResult.Fail("This shift overlaps another active shift.");
            }

            _db.ShiftExceptions.Add(new ShiftException
            {
                ShiftExceptionId = Guid.NewGuid(),
                ShiftId = shift.ShiftId,
                ExceptionDate = input.ExceptionDate,
                ExceptionType = input.ExceptionType,
                StartTime = special ? input.StartTime : null,
                EndTime = special ? input.EndTime : null,
                Reason = reason
            });

            if (special)
                await NotifyNewHoursAsync(shift.ShiftId, input.ExceptionDate, input.StartTime!.Value, input.EndTime!.Value);
            else
                await CancelBookingsAsync(doctorId, shift.ShiftId, input.ExceptionDate);

            // One SaveChanges = one transaction: everything is saved together
            await _db.SaveChangesAsync();

            return ServiceResult.Success();
        }

        public async Task<ServiceResult> DeleteAsync(string doctorId, Guid shiftExceptionId)
        {
            var today = DateOnly.FromDateTime(CairoNow());
            var exception = await OwnedBy(doctorId)
                .Include(e => e.Shift)
                .FirstOrDefaultAsync(e => e.ShiftExceptionId == shiftExceptionId && e.ExceptionDate >= today);
            if (exception is null)
                return ServiceResult.Fail("Exception not found.");

            var shift = exception.Shift;

            // The shift goes back to its usual hours, so that time must still be free
            if (shift.IsActive && await OverlapsAsync(doctorId, exception.ExceptionDate,
                    shift.StartTime, shift.EndTime, shift.ShiftId))
                return ServiceResult.Fail("This shift overlaps another active shift.");

            _db.ShiftExceptions.Remove(exception);

            // Cancelled bookings stay cancelled. Bookings kept with special hours hear about the change
            if (exception.ExceptionType == ShiftExceptionType.SpecialWorkingHours)
                await NotifyNewHoursAsync(shift.ShiftId, exception.ExceptionDate, shift.StartTime, shift.EndTime);

            await _db.SaveChangesAsync();

            return ServiceResult.Success();
        }

        private IQueryable<ShiftException> OwnedBy(string doctorId) =>
            _db.ShiftExceptions.Where(e => !e.Shift.IsDeleted
                && !e.Shift.DoctorLocation.IsDeleted
                && e.Shift.DoctorLocation.DoctorId == doctorId);

        // Is the doctor busy at that time on that date? The shift being changed is not counted
        private async Task<bool> OverlapsAsync(string doctorId, DateOnly date,
            TimeOnly start, TimeOnly end, Guid ignoreShiftId)
        {
            var overlapsExtra = await _db.AdditionalShifts.AnyAsync(s => s.IsActive && !s.IsDeleted
                && !s.DoctorLocation.IsDeleted
                && s.DoctorLocation.DoctorId == doctorId
                && s.ShiftDate == date
                && s.StartTime < end && start < s.EndTime);
            if (overlapsExtra)
                return true;

            var day = date.DayOfWeek;
            var others = await _db.Shifts
                .Where(s => s.IsActive && !s.IsDeleted
                    && !s.DoctorLocation.IsDeleted
                    && s.DoctorLocation.DoctorId == doctorId
                    && s.ShiftId != ignoreShiftId
                    && s.ShiftDays.Any(d => d.DayOfWeek == day))
                .Select(s => new
                {
                    s.StartTime,
                    s.EndTime,
                    Exception = s.ShiftExceptions.FirstOrDefault(e => e.ExceptionDate == date)
                })
                .ToListAsync();

            // A blocked shift is free that day, and special hours replace the usual ones
            return others.Any(s =>
                s.Exception?.ExceptionType != ShiftExceptionType.Blocked
                && (s.Exception?.StartTime ?? s.StartTime) < end
                && start < (s.Exception?.EndTime ?? s.EndTime));
        }

        private Task<List<Appointment>> BookingsOfAsync(Guid shiftId, DateOnly date) =>
            _db.Appointments
                .Where(a => a.ShiftId == shiftId
                    && a.AppointmentDate == date
                    && a.Status == AppointmentStatus.Confirmed)
                .ToListAsync();

        private async Task CancelBookingsAsync(string doctorId, Guid shiftId, DateOnly date)
        {
            foreach (var appointment in await BookingsOfAsync(shiftId, date))
            {
                appointment.Status = AppointmentStatus.Cancelled;
                appointment.CancelledAtUtc = DateTimeOffset.UtcNow;
                appointment.CancelledByUserId = doctorId;
                appointment.CancellationReason = "The doctor cancelled the shift on that day.";

                await _reminders.CancelAppointmentReminderAsync(appointment.AppointmentId, saveChanges: false);
                await NotifyAsync(appointment, NotificationEventType.AppointmentCancelled,
                    "Appointment cancelled",
                    $"The doctor cancelled your appointment on {date:yyyy-MM-dd}.");
            }

            // Temporary holds are deleted so they can't be confirmed
            var holds = await _db.BookingHolds
                .Where(h => h.ShiftId == shiftId && h.AppointmentDate == date)
                .ToListAsync();
            _db.BookingHolds.RemoveRange(holds);
        }

        private async Task NotifyNewHoursAsync(Guid shiftId, DateOnly date, TimeOnly start, TimeOnly end)
        {
            // There is no "changed" event type, so the booking is confirmed again with the new hours
            var nowUtc = DateTimeOffset.UtcNow;
            var newStartUtc = CairoTime.ToUtc(date, start);
            foreach (var appointment in await BookingsOfAsync(shiftId, date))
            {
                await NotifyAsync(appointment, NotificationEventType.AppointmentConfirmed,
                    "Appointment hours changed",
                    $"Your appointment on {date:yyyy-MM-dd} is now from {start:HH:mm} to {end:HH:mm}.");

                // The 24-hour reminder follows the new start (D-06): a reminder not sent yet is replaced.
                // One already sent isn't repeated - the patient was just told the new hours
                var hasPending = await _db.Reminders.AnyAsync(r => r.AppointmentId == appointment.AppointmentId
                                                                    && r.Status == ReminderStatus.Pending);
                if (hasPending)
                {
                    await _reminders.CancelAppointmentReminderAsync(appointment.AppointmentId, saveChanges: false);
                    await _reminders.ScheduleAppointmentReminderAsync(appointment.AppointmentId, appointment.PatientId,
                        newStartUtc, nowUtc, saveChanges: false);
                }
            }
        }

        private Task NotifyAsync(Appointment appointment, NotificationEventType eventType,
            string title, string body) =>
            _notifications.CreateAsync(new CreateNotificationDto
            {
                UserId = appointment.PatientId,
                EventType = eventType,
                Title = title,
                Body = body,
                AppointmentId = appointment.AppointmentId
            }, saveChanges: false);

        private static DateTime CairoNow()
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(
                OperatingSystem.IsWindows() ? "Egypt Standard Time" : "Africa/Cairo");
            return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone);
        }
    }
}