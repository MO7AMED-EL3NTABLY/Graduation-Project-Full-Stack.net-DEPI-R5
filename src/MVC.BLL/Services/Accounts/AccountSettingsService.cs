using Microsoft.AspNetCore.Identity;
using MVC.BLL.Common;
using MVC.BLL.DTOs.Accounts;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Entities.Accounts;

namespace MVC.BLL.Services.Accounts
{
    // Settings page for patient and doctor: name, photo, email, phone and password
    public class AccountSettingsService : IAccountSettingsService
    {
        private readonly MediCareDbContext _db;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IFileStorage _files;
        private readonly IPhoneVerificationService _phoneVerification;
        private readonly IEmailVerificationService _emailVerification;

        public AccountSettingsService(
            MediCareDbContext db,
            UserManager<ApplicationUser> userManager,
            IFileStorage files,
            IPhoneVerificationService phoneVerification,
            IEmailVerificationService emailVerification)
        {
            _db = db;
            _userManager = userManager;
            _files = files;
            _phoneVerification = phoneVerification;
            _emailVerification = emailVerification;
        }

        public async Task<AccountSettingsDto?> GetAsync(string userId)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user is null)
                return null;

            return new AccountSettingsDto
            {
                UserId = user.Id,
                FullName = user.FullName,
                Email = user.Email ?? string.Empty,
                EmailConfirmed = user.EmailConfirmed,
                PhoneNumber = ContactFormat.FormatPhone(user.PhoneNumber),
                PhoneConfirmed = user.PhoneNumberConfirmed,
                HasPhoto = !string.IsNullOrEmpty(user.ProfilePhotoStorageKey)
            };
        }

        public async Task<ServiceResult> UpdatePatientProfileAsync(string userId, string fullName, FileUpload? newPhoto)
        {
            if (string.IsNullOrWhiteSpace(fullName))
                return ServiceResult.Fail("Full name is required.");

            var user = await _userManager.FindByIdAsync(userId);
            if (user is null)
                return ServiceResult.Fail("Account not found.");

            return await UpdateNameAndPhotoAsync(_userManager, _files, user, fullName, newPhoto);
        }

        // Shared with the doctor's Professional profile
        internal static async Task<ServiceResult> UpdateNameAndPhotoAsync(
            UserManager<ApplicationUser> userManager, IFileStorage files, ApplicationUser user, string fullName, FileUpload? newPhoto)
        {
            string? newKey = null;
            if (newPhoto is not null && newPhoto.Length > 0)
            {
                var photoError = FileRules.ValidatePhoto(newPhoto);
                if (photoError is not null)
                    return ServiceResult.Fail(photoError);
                newKey = await files.SaveAsync(newPhoto, AccountService.PhotosFolder);
            }

            var oldKey = user.ProfilePhotoStorageKey;
            user.FullName = fullName.Trim();
            if (newKey is not null)
                user.ProfilePhotoStorageKey = newKey;

            var result = await userManager.UpdateAsync(user);
            if (!result.Succeeded)
            {
                if (newKey is not null)
                    files.Delete(newKey);
                return ServiceResult.Fail(result.Errors.Select(e => e.Description));
            }

            // The old photo is deleted after the new one is saved
            if (newKey is not null && !string.IsNullOrEmpty(oldKey))
                files.Delete(oldKey);

            return ServiceResult.Success();
        }

        // The current email stays active; a 6-digit code goes to the new email (10 minutes)
        public Task<ServiceResult> RequestEmailChangeAsync(string userId, string newEmail) =>
            _emailVerification.SendChangeCodeAsync(userId, newEmail);

        public Task<ServiceResult> ResendEmailChangeCodeAsync(string userId) =>
            _emailVerification.ResendChangeCodeAsync(userId);

        // The email (and the user name) change only after the code is verified
        public Task<ServiceResult> VerifyEmailChangeAsync(string userId, string code) =>
            _emailVerification.VerifyChangeCodeAsync(userId, code);

        public Task<(string? PendingEmail, int ResendInSeconds)> GetPendingEmailAsync(string userId) =>
            _emailVerification.GetActiveCodeInfoAsync(userId, emailChange: true);

        public Task<ServiceResult> RequestPhoneChangeAsync(string userId, string newPhoneNumber) =>
            _phoneVerification.SendCodeAsync(userId, newPhoneNumber);

        public async Task<ServiceResult> ChangePasswordAsync(string userId, string currentPassword, string newPassword)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user is null)
                return ServiceResult.Fail("Account not found.");
            if (currentPassword == newPassword)
                return ServiceResult.Fail("Your new password must be different from the old one.");

            var result = await _userManager.ChangePasswordAsync(user, currentPassword, newPassword);
            if (result.Succeeded)
                return ServiceResult.Success();

            if (result.Errors.Any(e => e.Code == "PasswordMismatch"))
                return ServiceResult.Fail("Current password is incorrect.");
            return ServiceResult.Fail(result.Errors.Select(e => e.Description));
        }
    }
}
