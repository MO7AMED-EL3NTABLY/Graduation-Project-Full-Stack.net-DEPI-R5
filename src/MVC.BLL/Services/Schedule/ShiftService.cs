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
    public class ShiftService : IShiftService
    {
        private const int MaxPatientsLimit = 200;

        private readonly MediCareDbContext _db;
        private readonly INotificationService _notifications;
        private readonly IReminderService _reminders;

        public ShiftService(MediCareDbContext db, INotificationService notifications, IReminderService reminders)
        {
            _db = db;
            _notifications = notifications;
            _reminders = reminders;
        }

        public Task<List<ShiftListItemDto>> GetAllAsync(string doctorId) =>
            OwnedBy(doctorId)
                .OrderBy(s => s.DoctorLocation.Location.Name)
                .ThenBy(s => s.StartTime)
                .Select(ToDto)
                .ToListAsync();

        public Task<ShiftListItemDto?> GetAsync(string doctorId, Guid shiftId) =>
            OwnedBy(doctorId)
                .Where(s => s.ShiftId == shiftId)
                .Select(ToDto)
                .FirstOrDefaultAsync();

        public async Task<ServiceResult> CreateAsync(string doctorId, ShiftInputDto input)
        {
            var error = await ValidateAsync(doctorId, input, null);
            if (error is not null)
                return ServiceResult.Fail(error);

            _db.Shifts.Add(new Shift
            {
                ShiftId = Guid.NewGuid(),
                DoctorLocationId = input.DoctorLocationId,
                StartTime = input.StartTime,
                EndTime = input.EndTime,
                MaxPatients = input.MaxPatients,
                IsActive = true,
                ShiftDays = input.Days.Distinct().Select(day => new ShiftDay { DayOfWeek = day }).ToList()
            });
            await _db.SaveChangesAsync();

            return ServiceResult.Success();
        }

        public async Task<ServiceResult> UpdateAsync(string doctorId, Guid shiftId, ShiftInputDto input)
        {
            var shift = await OwnedBy(doctorId)
                .Include(s => s.ShiftDays)
                .FirstOrDefaultAsync(s => s.ShiftId == shiftId);
            if (shift is null)
                return ServiceResult.Fail("Shift not found.");

            // Changing days or times would break bookings that already exist
            if (await HasUpcomingBookingsAsync(shiftId))
                return ServiceResult.Fail("This shift has upcoming bookings and can't be edited.");

            var error = await ValidateAsync(doctorId, input, shiftId);
            if (error is not null)
                return ServiceResult.Fail(error);

            shift.DoctorLocationId = input.DoctorLocationId;
            shift.StartTime = input.StartTime;
            shift.EndTime = input.EndTime;
            shift.MaxPatients = input.MaxPatients;

            // Remove the unchecked days and add the new ones
            var newDays = input.Days.Distinct().ToList();
            var oldDays = shift.ShiftDays.Select(d => d.DayOfWeek).ToList();
            _db.ShiftDays.RemoveRange(shift.ShiftDays.Where(d => !newDays.Contains(d.DayOfWeek)).ToList());
            _db.ShiftDays.AddRange(newDays.Except(oldDays)
                .Select(day => new ShiftDay { ShiftId = shiftId, DayOfWeek = day }));

            await _db.SaveChangesAsync();

            return ServiceResult.Success();
        }

        public async Task<ServiceResult> SetActiveAsync(string doctorId, Guid shiftId, bool isActive)
        {
            var shift = await OwnedBy(doctorId)
                .Include(s => s.ShiftDays)
                .FirstOrDefaultAsync(s => s.ShiftId == shiftId);
            if (shift is null)
                return ServiceResult.Fail("Shift not found.");

            if (isActive)
            {
                var days = shift.ShiftDays.Select(d => d.DayOfWeek).ToList();
                if (await OverlapsAsync(doctorId, days, shift.StartTime, shift.EndTime, shiftId))
                    return ServiceResult.Fail("This shift overlaps another active shift.");
            }

            shift.IsActive = isActive;
            if (!isActive)
                await CancelUpcomingAsync(shift);

            // One SaveChanges = one transaction: the shift and its bookings change together
            await _db.SaveChangesAsync();

            return ServiceResult.Success();
        }

        // Deactivation (fix 6, Schema: Shifts): every active hold is invalidated; Confirmed appointments of
        // upcoming occurrences are cancelled and the patients notified. An occurrence already in progress keeps
        // its Confirmed appointments (the visits go ahead) and their reminders
        private async Task CancelUpcomingAsync(Shift shift)
        {
            var nowUtc = DateTimeOffset.UtcNow;
            var nowCairo = SystemCancellations.CairoNow();
            var today = DateOnly.FromDateTime(nowCairo);

            var candidates = await _db.Appointments
                .Where(a => a.ShiftId == shift.ShiftId && a.Status == AppointmentStatus.Confirmed && a.AppointmentDate >= today)
                .ToListAsync();
            var specialStarts = await SystemCancellations.ExceptionStartsAsync(_db, shift.ShiftId, today);

            var upcoming = candidates
                .Where(a => a.AppointmentDate.ToDateTime(specialStarts.GetValueOrDefault(a.AppointmentDate, shift.StartTime)) > nowCairo)
                .ToList();
            await SystemCancellations.CancelAsync(_db, _notifications, _reminders, upcoming, nowUtc);

            _db.BookingHolds.RemoveRange(await _db.BookingHolds.Where(h => h.ShiftId == shift.ShiftId).ToListAsync());
        }

        private IQueryable<Shift> OwnedBy(string doctorId) =>
            _db.Shifts.Where(s => !s.IsDeleted
                && !s.DoctorLocation.IsDeleted
                && s.DoctorLocation.DoctorId == doctorId);

        private static readonly Expression<Func<Shift, ShiftListItemDto>> ToDto = s => new ShiftListItemDto
        {
            ShiftId = s.ShiftId,
            DoctorLocationId = s.DoctorLocationId,
            ClinicName = s.DoctorLocation.Location.Name,
            Days = s.ShiftDays.Select(d => d.DayOfWeek).ToList(),
            StartTime = s.StartTime,
            EndTime = s.EndTime,
            MaxPatients = s.MaxPatients,
            IsActive = s.IsActive
        };

        private async Task<string?> ValidateAsync(string doctorId, ShiftInputDto input, Guid? ignoreShiftId)
        {
            var ownsClinic = await _db.DoctorLocations.AnyAsync(d =>
                d.DoctorLocationId == input.DoctorLocationId && d.DoctorId == doctorId && !d.IsDeleted);
            if (!ownsClinic)
                return "Clinic not found.";

            if (input.Days.Count == 0 || input.Days.Any(d => !Enum.IsDefined(d)))
                return "Choose at least one day.";

            if (input.EndTime <= input.StartTime)
                return "The end time must be after the start time.";

            if (input.MaxPatients < 1 || input.MaxPatients > MaxPatientsLimit)
                return "Enter a valid number of patients.";

            if (await OverlapsAsync(doctorId, input.Days, input.StartTime, input.EndTime, ignoreShiftId))
                return "This shift overlaps another active shift.";

            return null;
        }

        // The doctor can't be in two places at once, so all their clinics are checked
        private async Task<bool> OverlapsAsync(string doctorId, List<DayOfWeek> days,
            TimeOnly start, TimeOnly end, Guid? ignoreShiftId)
        {
            var busyDays = await OwnedBy(doctorId)
                .Where(s => s.IsActive && s.ShiftId != ignoreShiftId
                    && s.StartTime < end && start < s.EndTime)
                .SelectMany(s => s.ShiftDays.Select(d => d.DayOfWeek))
                .ToListAsync();

            if (busyDays.Any(days.Contains))
                return true;

            // Extra shifts that are still to come on one of those week days
            var today = CairoToday();
            var extraDates = await _db.AdditionalShifts
                .Where(s => s.IsActive && !s.IsDeleted
                    && !s.DoctorLocation.IsDeleted
                    && s.DoctorLocation.DoctorId == doctorId
                    && s.ShiftDate >= today
                    && s.StartTime < end && start < s.EndTime)
                .Select(s => s.ShiftDate)
                .ToListAsync();

            if (extraDates.Any(date => days.Contains(date.DayOfWeek)))
                return true;

            // Special hours set on a coming date by one of the other shifts
            var specialDates = await _db.ShiftExceptions
                .Where(e => e.ExceptionDate >= today
                    && e.ExceptionType == ShiftExceptionType.SpecialWorkingHours
                    && e.ShiftId != ignoreShiftId
                    && e.Shift.IsActive && !e.Shift.IsDeleted
                    && !e.Shift.DoctorLocation.IsDeleted
                    && e.Shift.DoctorLocation.DoctorId == doctorId
                    && e.StartTime < end && start < e.EndTime)
                .Select(e => e.ExceptionDate)
                .ToListAsync();

            return specialDates.Any(date => days.Contains(date.DayOfWeek));
        }

        private Task<bool> HasUpcomingBookingsAsync(Guid shiftId)
        {
            var today = CairoToday();
            return _db.Appointments.AnyAsync(a => a.ShiftId == shiftId
                && a.Status == AppointmentStatus.Confirmed
                && a.AppointmentDate >= today);
        }

        private static DateOnly CairoToday()
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(
                OperatingSystem.IsWindows() ? "Egypt Standard Time" : "Africa/Cairo");
            return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone));
        }
    }
}