using System.Linq.Expressions;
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
    public class AdditionalShiftService : IAdditionalShiftService
    {
        private const int MaxPatientsLimit = 200;

        private readonly MediCareDbContext _db;
        private readonly INotificationService _notifications;
        private readonly IReminderService _reminders;

        public AdditionalShiftService(
            MediCareDbContext db,
            INotificationService notifications,
            IReminderService reminders)
        {
            _db = db;
            _notifications = notifications;
            _reminders = reminders;
        }

        // Only today and later: old extra shifts are history
        public Task<List<AdditionalShiftListItemDto>> GetAllAsync(string doctorId) =>
            UpcomingOf(doctorId)
                .OrderBy(s => s.ShiftDate)
                .ThenBy(s => s.StartTime)
                .Select(ToDto)
                .ToListAsync();

        public Task<AdditionalShiftListItemDto?> GetAsync(string doctorId, Guid additionalShiftId) =>
            UpcomingOf(doctorId)
                .Where(s => s.AdditionalShiftId == additionalShiftId)
                .Select(ToDto)
                .FirstOrDefaultAsync();

        public async Task<ServiceResult> CreateAsync(string doctorId, AdditionalShiftInputDto input)
        {
            var error = await ValidateAsync(doctorId, input, null);
            if (error is not null)
                return ServiceResult.Fail(error);

            _db.AdditionalShifts.Add(new AdditionalShift
            {
                AdditionalShiftId = Guid.NewGuid(),
                DoctorLocationId = input.DoctorLocationId,
                ShiftDate = input.ShiftDate,
                StartTime = input.StartTime,
                EndTime = input.EndTime,
                MaxPatients = input.MaxPatients,
                IsActive = true
            });
            await _db.SaveChangesAsync();

            return ServiceResult.Success();
        }

        public async Task<ServiceResult> UpdateAsync(string doctorId, Guid additionalShiftId, AdditionalShiftInputDto input)
        {
            var shift = await UpcomingOf(doctorId)
                .FirstOrDefaultAsync(s => s.AdditionalShiftId == additionalShiftId);
            if (shift is null)
                return ServiceResult.Fail("Shift not found.");

            // Changing the date or time would break bookings or active holds that already exist
            var utcNow = DateTimeOffset.UtcNow;
            var hasBookingsOrHolds = await _db.Appointments.AnyAsync(a =>
                    a.AdditionalShiftId == additionalShiftId && a.Status == AppointmentStatus.Confirmed)
                || await _db.BookingHolds.AnyAsync(h =>
                    h.AdditionalShiftId == additionalShiftId && h.ExpiresAtUtc > utcNow);
            if (hasBookingsOrHolds)
                return ServiceResult.Fail("This shift has upcoming bookings and can't be edited.");

            var error = await ValidateAsync(doctorId, input, additionalShiftId);
            if (error is not null)
                return ServiceResult.Fail(error);

            shift.DoctorLocationId = input.DoctorLocationId;
            shift.ShiftDate = input.ShiftDate;
            shift.StartTime = input.StartTime;
            shift.EndTime = input.EndTime;
            shift.MaxPatients = input.MaxPatients;
            await _db.SaveChangesAsync();

            return ServiceResult.Success();
        }

        public async Task<ServiceResult> SetActiveAsync(string doctorId, Guid additionalShiftId, bool isActive)
        {
            var shift = await UpcomingOf(doctorId)
                .Include(s => s.DoctorLocation).ThenInclude(dl => dl.Location)
                .Include(s => s.DoctorLocation).ThenInclude(dl => dl.Doctor).ThenInclude(d => d.User)
                .FirstOrDefaultAsync(s => s.AdditionalShiftId == additionalShiftId);
            if (shift is null)
                return ServiceResult.Fail("Shift not found.");

            if (shift.IsActive == isActive)
                return ServiceResult.Success();

            if (isActive && await _db.VacationDays.AnyAsync(v => v.DoctorId == doctorId
                && v.StartDate <= shift.ShiftDate && shift.ShiftDate <= v.EndDate))
                return ServiceResult.Fail("You are on vacation on that date.");
            if (isActive && await OverlapsAsync(doctorId, shift.ShiftDate, shift.StartTime, shift.EndTime, additionalShiftId))
                return ServiceResult.Fail("This shift overlaps another active shift.");

            await using var transaction = await _db.Database.BeginTransactionAsync();

            shift.IsActive = isActive;

            // Spec Section 6.3 & 13: Deactivating an additional shift invalidates its active holds.
            // If deactivated before it starts, cancels its Confirmed appointments, cancels reminders,
            // and notifies patients. If already in progress, keeps Confirmed appointments valid.
            if (!isActive)
            {
                var utcNow = DateTimeOffset.UtcNow;
                var nowCairo = CairoTime.Now();
                var today = DateOnly.FromDateTime(nowCairo.DateTime);
                var nowTime = TimeOnly.FromDateTime(nowCairo.DateTime);

                var holds = await _db.BookingHolds
                    .Where(h => h.AdditionalShiftId == additionalShiftId)
                    .ToListAsync();
                if (holds.Count > 0)
                    _db.BookingHolds.RemoveRange(holds);

                var hasStarted = shift.ShiftDate < today
                    || (shift.ShiftDate == today && shift.StartTime <= nowTime);

                if (!hasStarted)
                {
                    var appointments = await _db.Appointments
                        .Where(a => a.AdditionalShiftId == additionalShiftId
                                 && a.Status == AppointmentStatus.Confirmed)
                        .ToListAsync();

                    var doctorName = shift.DoctorLocation.Doctor.User.FullName;
                    var locationName = shift.DoctorLocation.Location.Name;

                    foreach (var appointment in appointments)
                    {
                        appointment.Status = AppointmentStatus.Cancelled;
                        appointment.CancelledAtUtc = utcNow;
                        appointment.CancelledByUserId = null; // System cancellation
                        appointment.CancellationReason = null;

                        await _reminders.CancelAppointmentReminderAsync(appointment.AppointmentId, saveChanges: false);
                        await _notifications.CreateAsync(new CreateNotificationDto
                        {
                            UserId = appointment.PatientId,
                            EventType = NotificationEventType.AppointmentCancelled,
                            Title = "Appointment cancelled",
                            Body = $"Your appointment with Dr. {doctorName} at {locationName} on {appointment.AppointmentDate:yyyy-MM-dd} was cancelled because the shift was deactivated.",
                            AppointmentId = appointment.AppointmentId
                        }, saveChanges: false);
                    }
                }
            }

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();

            return ServiceResult.Success();
        }

        private IQueryable<AdditionalShift> UpcomingOf(string doctorId)
        {
            var today = DateOnly.FromDateTime(CairoNow());
            return _db.AdditionalShifts.Where(s => !s.IsDeleted
                && !s.DoctorLocation.IsDeleted
                && s.DoctorLocation.DoctorId == doctorId
                && s.ShiftDate >= today);
        }

        private static readonly Expression<Func<AdditionalShift, AdditionalShiftListItemDto>> ToDto = s => new AdditionalShiftListItemDto
        {
            AdditionalShiftId = s.AdditionalShiftId,
            DoctorLocationId = s.DoctorLocationId,
            ClinicName = s.DoctorLocation.Location.Name,
            ShiftDate = s.ShiftDate,
            StartTime = s.StartTime,
            EndTime = s.EndTime,
            MaxPatients = s.MaxPatients,
            IsActive = s.IsActive
        };

        private async Task<string?> ValidateAsync(string doctorId, AdditionalShiftInputDto input, Guid? ignoreId)
        {
            var ownsClinic = await _db.DoctorLocations.AnyAsync(d =>
                d.DoctorLocationId == input.DoctorLocationId && d.DoctorId == doctorId && !d.IsDeleted);
            if (!ownsClinic)
                return "Clinic not found.";

            if (input.ShiftDate.ToDateTime(input.StartTime) <= CairoNow())
                return "Choose a date and time in the future.";

            if (input.EndTime <= input.StartTime)
                return "The end time must be after the start time.";

            if (input.MaxPatients < 1 || input.MaxPatients > MaxPatientsLimit)
                return "Enter a valid number of patients.";

            if (await _db.VacationDays.AnyAsync(v => v.DoctorId == doctorId
                && v.StartDate <= input.ShiftDate && input.ShiftDate <= v.EndDate))
                return "You are on vacation on that date.";
            if (await OverlapsAsync(doctorId, input.ShiftDate, input.StartTime, input.EndTime, ignoreId))
                return "This shift overlaps another active shift.";

            return null;
        }

        // Checks both the other extra shifts on that date and the weekly shifts on that week day
        private async Task<bool> OverlapsAsync(string doctorId, DateOnly date,
            TimeOnly start, TimeOnly end, Guid? ignoreId)
        {
            var overlapsExtra = await UpcomingOf(doctorId).AnyAsync(s => s.IsActive
                && s.AdditionalShiftId != ignoreId
                && s.ShiftDate == date
                && s.StartTime < end && start < s.EndTime);
            if (overlapsExtra)
                return true;

            var day = date.DayOfWeek;
            var weekly = await _db.Shifts
                .Where(s => s.IsActive && !s.IsDeleted
                    && !s.DoctorLocation.IsDeleted
                    && s.DoctorLocation.DoctorId == doctorId
                    && s.ShiftDays.Any(d => d.DayOfWeek == day))
                .Select(s => new
                {
                    s.StartTime,
                    s.EndTime,
                    Exception = s.ShiftExceptions.FirstOrDefault(e => e.ExceptionDate == date)
                })
                .ToListAsync();

            // A blocked shift is free that day, and special hours replace the usual ones
            return weekly.Any(s =>
                s.Exception?.ExceptionType != ShiftExceptionType.Blocked
                && (s.Exception?.StartTime ?? s.StartTime) < end
                && start < (s.Exception?.EndTime ?? s.EndTime));
        }

        private static DateTime CairoNow()
        {
            return CairoTime.Now().DateTime;
        }
    }
}