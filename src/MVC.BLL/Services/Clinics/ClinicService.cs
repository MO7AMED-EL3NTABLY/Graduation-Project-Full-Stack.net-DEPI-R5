using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using MVC.BLL.Common;
using MVC.BLL.DTOs.Clinics;
using MVC.BLL.DTOs.Notifications;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Entities.Locations;
using MVC.DAL.Enums;

namespace MVC.BLL.Services.Clinics
{
    public class ClinicService : IClinicService
    {
        private const decimal MaxVisitFee = 100000;

        private readonly MediCareDbContext _db;
        private readonly INotificationService _notifications;
        private readonly IReminderService _reminders;

        public ClinicService(
            MediCareDbContext db,
            INotificationService notifications,
            IReminderService reminders)
        {
            _db = db;
            _notifications = notifications;
            _reminders = reminders;
        }

        public Task<List<ClinicListItemDto>> GetAllAsync(string doctorId) =>
            OwnedBy(doctorId)
                .OrderBy(d => d.Location.Name)
                .Select(d => new ClinicListItemDto
                {
                    DoctorLocationId = d.DoctorLocationId,
                    Name = d.Location.Name,
                    LocationType = d.Location.LocationType,
                    Governorate = d.Location.Governorate,
                    City = d.Location.City,
                    Address = d.Location.Address,
                    VisitFee = d.VisitFee,
                    IsActive = d.IsActive,
                    WeeklyShifts = _db.Shifts.Count(s => s.DoctorLocationId == d.DoctorLocationId && s.IsActive && !s.IsDeleted)
                })
                .ToListAsync();

        public Task<ClinicListItemDto?> GetAsync(string doctorId, Guid doctorLocationId) =>
            OwnedBy(doctorId)
                .Where(d => d.DoctorLocationId == doctorLocationId)
                .Select(ToDto)
                .FirstOrDefaultAsync();

        public async Task<ServiceResult> CreateAsync(string doctorId, ClinicInputDto input)
        {
            var error = Validate(input);
            if (error is not null)
                return ServiceResult.Fail(error);

            // Each doctor has their own location, so both rows are created together
            var location = new Location { LocationId = Guid.NewGuid() };
            Fill(location, input);

            _db.DoctorLocations.Add(new DoctorLocation
            {
                DoctorLocationId = Guid.NewGuid(),
                DoctorId = doctorId,
                Location = location,
                VisitFee = input.VisitFee,
                IsActive = true
            });
            await _db.SaveChangesAsync();

            return ServiceResult.Success();
        }

        public async Task<ServiceResult> UpdateAsync(string doctorId, Guid doctorLocationId, ClinicInputDto input)
        {
            var error = Validate(input);
            if (error is not null)
                return ServiceResult.Fail(error);

            var clinic = await OwnedBy(doctorId)
                .Include(d => d.Location)
                .FirstOrDefaultAsync(d => d.DoctorLocationId == doctorLocationId);
            if (clinic is null)
                return ServiceResult.Fail("Clinic not found.");

            Fill(clinic.Location, input);
            clinic.VisitFee = input.VisitFee; // Old appointments keep the fee copied at booking
            await _db.SaveChangesAsync();

            return ServiceResult.Success();
        }

        public async Task<ServiceResult> SetActiveAsync(string doctorId, Guid doctorLocationId, bool isActive)
        {
            var clinic = await OwnedBy(doctorId)
                .Include(d => d.Location)
                .FirstOrDefaultAsync(d => d.DoctorLocationId == doctorLocationId);
            if (clinic is null)
                return ServiceResult.Fail("Clinic not found.");

            clinic.IsActive = isActive;
            if (!isActive)
                await CancelUpcomingBookingsAsync(doctorId, doctorLocationId, clinic.Location.Name);

            // One SaveChanges = one transaction: the clinic and its bookings change together
            await _db.SaveChangesAsync();

            return ServiceResult.Success();
        }

        private async Task CancelUpcomingBookingsAsync(string doctorId, Guid doctorLocationId, string clinicName)
        {
            var today = CairoToday();
            var now = DateTimeOffset.UtcNow;

            var appointments = await _db.Appointments
                .Where(a => a.Status == AppointmentStatus.Confirmed
                    && a.AppointmentDate >= today
                    && (a.Shift!.DoctorLocationId == doctorLocationId
                        || a.AdditionalShift!.DoctorLocationId == doctorLocationId))
                .ToListAsync();

            foreach (var appointment in appointments)
            {
                appointment.Status = AppointmentStatus.Cancelled;
                appointment.CancelledAtUtc = now;
                appointment.CancelledByUserId = doctorId;
                appointment.CancellationReason = "The clinic was deactivated by the doctor.";

                await _reminders.CancelAppointmentReminderAsync(appointment.AppointmentId, saveChanges: false);
                await _notifications.CreateAsync(new CreateNotificationDto
                {
                    UserId = appointment.PatientId,
                    EventType = NotificationEventType.AppointmentCancelled,
                    Title = "Appointment cancelled",
                    Body = $"Your appointment at {clinicName} on {appointment.AppointmentDate:yyyy-MM-dd} was cancelled because the clinic was deactivated.",
                    AppointmentId = appointment.AppointmentId
                }, saveChanges: false);
            }

            // Temporary holds are deleted so they can't be confirmed
            var holds = await _db.BookingHolds
                .Where(h => h.Shift!.DoctorLocationId == doctorLocationId
                    || h.AdditionalShift!.DoctorLocationId == doctorLocationId)
                .ToListAsync();
            _db.BookingHolds.RemoveRange(holds);
        }

        private IQueryable<DoctorLocation> OwnedBy(string doctorId) =>
            _db.DoctorLocations.Where(d => d.DoctorId == doctorId && !d.IsDeleted);

        private static readonly Expression<Func<DoctorLocation, ClinicListItemDto>> ToDto = d => new ClinicListItemDto
        {
            DoctorLocationId = d.DoctorLocationId,
            Name = d.Location.Name,
            LocationType = d.Location.LocationType,
            Governorate = d.Location.Governorate,
            City = d.Location.City,
            Address = d.Location.Address,
            VisitFee = d.VisitFee,
            IsActive = d.IsActive
        };

        private static string? Validate(ClinicInputDto input)
        {
            if (string.IsNullOrWhiteSpace(input.Name) || string.IsNullOrWhiteSpace(input.Governorate)
                || string.IsNullOrWhiteSpace(input.City) || string.IsNullOrWhiteSpace(input.Address))
                return "Fill in all the clinic details.";

            if (!Enum.IsDefined(input.LocationType))
                return "Choose the location type.";

            if (input.VisitFee <= 0 || input.VisitFee > MaxVisitFee)
                return "Enter a valid visit fee.";

            return null;
        }

        private static void Fill(Location location, ClinicInputDto input)
        {
            location.Name = input.Name.Trim();
            location.LocationType = input.LocationType;
            location.Governorate = input.Governorate.Trim();
            location.City = input.City.Trim();
            location.Address = input.Address.Trim();
        }

        private static DateOnly CairoToday()
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(
                OperatingSystem.IsWindows() ? "Egypt Standard Time" : "Africa/Cairo");
            return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone));
        }
    }
}