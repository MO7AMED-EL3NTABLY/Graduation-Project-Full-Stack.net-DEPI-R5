using Microsoft.EntityFrameworkCore;
using MVC.BLL.Common;
using MVC.BLL.DTOs.Notifications;
using MVC.BLL.DTOs.Schedule;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Entities.Locations;
using MVC.DAL.Enums;

namespace MVC.BLL.Services.Schedule
{
    public class VacationService : IVacationService
    {
        private readonly MediCareDbContext _db;
        private readonly INotificationService _notifications;
        private readonly IReminderService _reminders;

        public VacationService(MediCareDbContext db,
            INotificationService notifications, IReminderService reminders)
        {
            _db = db;
            _notifications = notifications;
            _reminders = reminders;
        }

        // Finished vacations are history
        public Task<List<VacationListItemDto>> GetAllAsync(string doctorId)
        {
            var today = CairoToday();
            return _db.VacationDays
                .Where(v => v.DoctorId == doctorId && v.EndDate >= today)
                .OrderBy(v => v.StartDate)
                .Select(v => new VacationListItemDto
                {
                    VacationDayId = v.VacationDayId,
                    StartDate = v.StartDate,
                    EndDate = v.EndDate
                })
                .ToListAsync();
        }

        public async Task<ServiceResult> CreateAsync(string doctorId, VacationInputDto input)
        {
            if (input.StartDate < CairoToday())
                return ServiceResult.Fail("The vacation can't start in the past.");

            if (input.EndDate < input.StartDate)
                return ServiceResult.Fail("The end date can't be before the start date.");

            var overlaps = await _db.VacationDays.AnyAsync(v => v.DoctorId == doctorId
                && v.StartDate <= input.EndDate && input.StartDate <= v.EndDate);
            if (overlaps)
                return ServiceResult.Fail("This vacation overlaps another vacation.");

            _db.VacationDays.Add(new VacationDay
            {
                VacationDayId = Guid.NewGuid(),
                DoctorId = doctorId,
                StartDate = input.StartDate,
                EndDate = input.EndDate
            });
            await CancelBookingsAsync(doctorId, input.StartDate, input.EndDate);

            // One SaveChanges = one transaction: the vacation and the cancellations go together
            await _db.SaveChangesAsync();

            return ServiceResult.Success();
        }

        public async Task<ServiceResult> DeleteAsync(string doctorId, Guid vacationDayId)
        {
            var today = CairoToday();
            var vacation = await _db.VacationDays.FirstOrDefaultAsync(v =>
                v.VacationDayId == vacationDayId && v.DoctorId == doctorId && v.EndDate >= today);
            if (vacation is null)
                return ServiceResult.Fail("Vacation not found.");

            // Cancelled bookings stay cancelled
            _db.VacationDays.Remove(vacation);
            await _db.SaveChangesAsync();

            return ServiceResult.Success();
        }

        // A vacation covers all the doctor's clinics, weekly and extra shifts
        private async Task CancelBookingsAsync(string doctorId, DateOnly from, DateOnly to)
        {
            var appointments = await _db.Appointments
                .Where(a => a.DoctorId == doctorId
                    && a.Status == AppointmentStatus.Confirmed
                    && a.AppointmentDate >= from && a.AppointmentDate <= to)
                .ToListAsync();

            foreach (var appointment in appointments)
            {
                appointment.Status = AppointmentStatus.Cancelled;
                appointment.CancelledAtUtc = DateTimeOffset.UtcNow;
                appointment.CancelledByUserId = null; // System cancellation: no user is recorded (Design Doc §7.5)
                appointment.CancellationReason = "The doctor is on vacation.";

                await _reminders.CancelAppointmentReminderAsync(appointment.AppointmentId, saveChanges: false);
                await _notifications.CreateAsync(new CreateNotificationDto
                {
                    UserId = appointment.PatientId,
                    EventType = NotificationEventType.AppointmentCancelled,
                    Title = "Appointment cancelled",
                    Body = $"The doctor cancelled your appointment on {appointment.AppointmentDate:yyyy-MM-dd}.",
                    AppointmentId = appointment.AppointmentId
                }, saveChanges: false);
            }

            // Temporary holds are deleted so they can't be confirmed
            var holds = await _db.BookingHolds
                .Where(h => h.AppointmentDate >= from && h.AppointmentDate <= to
                    && (h.Shift!.DoctorLocation.DoctorId == doctorId
                        || h.AdditionalShift!.DoctorLocation.DoctorId == doctorId))
                .ToListAsync();
            _db.BookingHolds.RemoveRange(holds);
        }

        private static DateOnly CairoToday()
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(
                OperatingSystem.IsWindows() ? "Egypt Standard Time" : "Africa/Cairo");
            return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone));
        }
    }
}