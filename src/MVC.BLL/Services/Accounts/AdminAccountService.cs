using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MVC.BLL.Common;
using MVC.BLL.DTOs.Accounts;
using MVC.BLL.DTOs.Notifications;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Entities.Accounts;
using MVC.DAL.Enums;

namespace MVC.BLL.Services.Accounts
{
    // Admin management of user accounts: list, activate/deactivate, create admin
    public class AdminAccountService : IAdminAccountService
    {
        private readonly MediCareDbContext _db;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly INotificationService _notifications;
        private readonly IReminderService _reminders;

        public AdminAccountService(
            MediCareDbContext db,
            UserManager<ApplicationUser> userManager,
            INotificationService notifications,
            IReminderService reminders)
        {
            _db = db;
            _userManager = userManager;
            _notifications = notifications;
            _reminders = reminders;
        }

        public async Task<List<AccountListItemDto>> GetAllAsync()
        {
            // Each account has exactly one role
            var query =
                from user in _db.Users
                join userRole in _db.UserRoles on user.Id equals userRole.UserId
                join role in _db.Roles on userRole.RoleId equals role.Id
                orderby user.FullName
                select new AccountListItemDto
                {
                    UserId = user.Id,
                    FullName = user.FullName,
                    Email = user.Email ?? string.Empty,
                    PhoneNumber = user.PhoneNumber,
                    Role = role.Name!,
                    IsActive = user.IsActive
                };

            return await query.ToListAsync();
        }

        public async Task<ServiceResult> SetActiveAsync(string userId, bool isActive, string currentAdminId)
        {
            if (userId == currentAdminId && !isActive)
                return ServiceResult.Fail("You can't deactivate your own account.");

            var user = await _userManager.FindByIdAsync(userId);
            if (user is null)
                return ServiceResult.Fail("Account not found.");

            if (user.IsActive == isActive)
                return ServiceResult.Success();

            await using var transaction = await _db.Database.BeginTransactionAsync();

            user.IsActive = isActive;

            // Saves the user with a new security stamp, so open sessions get signed out
            var result = await _userManager.UpdateSecurityStampAsync(user);
            if (!result.Succeeded)
                return ServiceResult.Fail(result.Errors.Select(e => e.Description));

            // Spec Section 3.4 & 10.1: Suspending a doctor or patient cancels affected Confirmed
            // appointments, invalidates active BookingHolds, cancels reminders, and sends notifications.
            // Reactivation never restores previously cancelled appointments.
            if (!isActive)
            {
                var utcNow = DateTimeOffset.UtcNow;

                if (await _userManager.IsInRoleAsync(user, AppRoles.Doctor))
                {
                    await HandleDoctorSuspensionAsync(user, utcNow);
                }
                else if (await _userManager.IsInRoleAsync(user, AppRoles.Patient))
                {
                    await HandlePatientSuspensionAsync(user, utcNow);
                }

                await _db.SaveChangesAsync();
            }

            await transaction.CommitAsync();
            return ServiceResult.Success();
        }

        private async Task HandleDoctorSuspensionAsync(ApplicationUser doctorUser, DateTimeOffset utcNow)
        {
            var doctorId = doctorUser.Id;

            // Cancel all Confirmed appointments for this doctor (including in-progress shifts)
            var appointments = await _db.Appointments
                .Include(a => a.Shift).ThenInclude(s => s!.DoctorLocation).ThenInclude(dl => dl.Location)
                .Include(a => a.AdditionalShift).ThenInclude(s => s!.DoctorLocation).ThenInclude(dl => dl.Location)
                .Where(a => a.DoctorId == doctorId && a.Status == AppointmentStatus.Confirmed)
                .ToListAsync();

            foreach (var appointment in appointments)
            {
                appointment.Status = AppointmentStatus.Cancelled;
                appointment.CancelledAtUtc = utcNow;
                appointment.CancelledByUserId = null; // System cancellation
                appointment.CancellationReason = "Doctor account suspended.";

                var locationName = appointment.Shift?.DoctorLocation.Location.Name
                    ?? appointment.AdditionalShift?.DoctorLocation.Location.Name
                    ?? "the clinic";

                await _reminders.CancelAppointmentReminderAsync(appointment.AppointmentId, saveChanges: false);
                await _notifications.CreateAsync(new CreateNotificationDto
                {
                    UserId = appointment.PatientId,
                    EventType = NotificationEventType.AppointmentCancelled,
                    Title = "Appointment cancelled",
                    Body = $"Your appointment with Dr. {doctorUser.FullName} at {locationName} on {appointment.AppointmentDate:yyyy-MM-dd} was cancelled because the doctor's account was suspended.",
                    AppointmentId = appointment.AppointmentId
                }, saveChanges: false);
            }

            // Invalidate all active holds on the suspended doctor's shifts & additional shifts
            var holds = await _db.BookingHolds
                .Where(h => (h.Shift != null && h.Shift.DoctorLocation.DoctorId == doctorId)
                         || (h.AdditionalShift != null && h.AdditionalShift.DoctorLocation.DoctorId == doctorId))
                .ToListAsync();

            if (holds.Count > 0)
                _db.BookingHolds.RemoveRange(holds);
        }

        private async Task HandlePatientSuspensionAsync(ApplicationUser patientUser, DateTimeOffset utcNow)
        {
            var patientId = patientUser.Id;
            var nowCairo = CairoTime.Now();
            var today = DateOnly.FromDateTime(nowCairo.DateTime);
            var nowTime = TimeOnly.FromDateTime(nowCairo.DateTime);

            // Cancel all future Confirmed appointments for this patient
            var candidates = await _db.Appointments
                .Include(a => a.Shift).ThenInclude(s => s!.DoctorLocation).ThenInclude(dl => dl.Location)
                .Include(a => a.AdditionalShift).ThenInclude(s => s!.DoctorLocation).ThenInclude(dl => dl.Location)
                .Where(a => a.PatientId == patientId
                         && a.Status == AppointmentStatus.Confirmed
                         && a.AppointmentDate >= today)
                .ToListAsync();

            foreach (var appointment in candidates)
            {
                var startTime = appointment.Shift?.StartTime
                    ?? appointment.AdditionalShift?.StartTime
                    ?? TimeOnly.MinValue;

                // Only future occurrences (today before start time, or any later date)
                if (appointment.AppointmentDate == today && startTime <= nowTime)
                    continue;

                appointment.Status = AppointmentStatus.Cancelled;
                appointment.CancelledAtUtc = utcNow;
                appointment.CancelledByUserId = null; // System cancellation
                appointment.CancellationReason = "Patient account suspended.";

                var locationName = appointment.Shift?.DoctorLocation.Location.Name
                    ?? appointment.AdditionalShift?.DoctorLocation.Location.Name
                    ?? "the clinic";

                await _reminders.CancelAppointmentReminderAsync(appointment.AppointmentId, saveChanges: false);

                // Spec Section 10.1: Doctor receives AppointmentCancelled when a patient is suspended
                await _notifications.CreateAsync(new CreateNotificationDto
                {
                    UserId = appointment.DoctorId,
                    EventType = NotificationEventType.AppointmentCancelled,
                    Title = "Appointment cancelled",
                    Body = $"{patientUser.FullName}'s appointment at {locationName} on {appointment.AppointmentDate:yyyy-MM-dd} was cancelled because the patient's account was suspended.",
                    AppointmentId = appointment.AppointmentId
                }, saveChanges: false);
            }

            // Invalidate all active holds belonging to the suspended patient
            var holds = await _db.BookingHolds
                .Where(h => h.PatientId == patientId)
                .ToListAsync();

            if (holds.Count > 0)
                _db.BookingHolds.RemoveRange(holds);
        }

        public async Task<ServiceResult> CreateAdminAsync(CreateAdminDto dto)
        {
            var email = dto.Email.Trim();
            if (await _userManager.FindByEmailAsync(email) is not null)
                return ServiceResult.Fail("An account with this email already exists.");

            // The account and its role are saved together, or nothing is saved
            await using var transaction = await _db.Database.BeginTransactionAsync();

            var admin = new ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FullName = dto.FullName.Trim(),
                IsActive = true
            };

            var create = await _userManager.CreateAsync(admin, dto.Password);
            if (!create.Succeeded)
                return ServiceResult.Fail(create.Errors.Select(e => e.Description));

            var addRole = await _userManager.AddToRoleAsync(admin, AppRoles.Admin);
            if (!addRole.Succeeded)
                return ServiceResult.Fail(addRole.Errors.Select(e => e.Description));

            await transaction.CommitAsync();
            return ServiceResult.Success();
        }
    }
}