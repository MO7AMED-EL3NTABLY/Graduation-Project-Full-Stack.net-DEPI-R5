using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using MVC.BLL.Common;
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

        public AdditionalShiftService(MediCareDbContext db, INotificationService notifications, IReminderService reminders)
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

            // Changing the date or time would break bookings that already exist
            var hasBookings = await _db.Appointments.AnyAsync(a =>
                a.AdditionalShiftId == additionalShiftId && a.Status == AppointmentStatus.Confirmed);
            if (hasBookings)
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
                .FirstOrDefaultAsync(s => s.AdditionalShiftId == additionalShiftId);
            if (shift is null)
                return ServiceResult.Fail("Shift not found.");

            if (isActive && await _db.VacationDays.AnyAsync(v => v.DoctorId == doctorId
                && v.StartDate <= shift.ShiftDate && shift.ShiftDate <= v.EndDate))
                return ServiceResult.Fail("You are on vacation on that date.");
            if (isActive && await OverlapsAsync(doctorId, shift.ShiftDate, shift.StartTime, shift.EndTime, additionalShiftId))
                return ServiceResult.Fail("This shift overlaps another active shift.");

            shift.IsActive = isActive;
            if (!isActive)
            {
                // Deactivation (fix 6, Schema: AdditionalShifts): active holds are invalidated; before it starts its
                // Confirmed appointments are cancelled and the patients notified; while in progress they stay valid
                if (shift.ShiftDate.ToDateTime(shift.StartTime) > SystemCancellations.CairoNow())
                {
                    var confirmed = await _db.Appointments
                        .Where(a => a.AdditionalShiftId == shift.AdditionalShiftId && a.Status == AppointmentStatus.Confirmed)
                        .ToListAsync();
                    await SystemCancellations.CancelAsync(_db, _notifications, _reminders, confirmed, DateTimeOffset.UtcNow);
                }
                _db.BookingHolds.RemoveRange(await _db.BookingHolds.Where(h => h.AdditionalShiftId == shift.AdditionalShiftId).ToListAsync());
            }

            // One SaveChanges = one transaction: the shift and its bookings change together
            await _db.SaveChangesAsync();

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
            var zone = TimeZoneInfo.FindSystemTimeZoneById(
                OperatingSystem.IsWindows() ? "Egypt Standard Time" : "Africa/Cairo");
            return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone);
        }
    }
}