using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using MVC.BLL.Common;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Entities.Accounts;

namespace MVC.BLL.Services.Accounts
{
    // Email verification code (registration + email change from Settings) - same rules as the phone code:
    // 6 digits - 10 minutes - 5 failed attempts - a new code after 60 seconds.
    // No new table: one row per user and purpose in Identity's AspNetUserTokens (LoginProvider "MediCare").
    // The code itself is never stored, only its hash
    public class EmailVerificationService : IEmailVerificationService
    {
        public const int CodeLifetimeMinutes = 10;
        public const int MaxFailedAttempts = 5;
        public const int ResendCooldownSeconds = 60;

        private const string TokenProvider = "MediCare";
        private const string ConfirmTokenName = "EmailConfirmationCode";
        private const string ChangeTokenName = "EmailChangeCode";

        private readonly MediCareDbContext _db;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IEmailSender _email;
        private readonly INotificationService _notifications;

        public EmailVerificationService(
            MediCareDbContext db,
            UserManager<ApplicationUser> userManager,
            IEmailSender email,
            INotificationService notifications)
        {
            _db = db;
            _userManager = userManager;
            _email = email;
            _notifications = notifications;
        }

        // ---------------- Registration: confirm the account email ----------------

        public async Task<ServiceResult> SendConfirmationCodeAsync(string userId)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user is null || string.IsNullOrEmpty(user.Email))
                return ServiceResult.Fail("Account not found.");
            if (user.EmailConfirmed)
                return ServiceResult.Success();

            return await SendAsync(user, ConfirmTokenName, user.Email,
                "Your MediCare verification code",
                "Confirm your email",
                "Thanks for joining MediCare. Enter this code on the verification page to confirm your email address.");
        }

        public async Task<ServiceResult> VerifyConfirmationCodeAsync(string userId, string code)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user is null)
                return ServiceResult.Fail("Account not found.");
            if (user.EmailConfirmed)
                return ServiceResult.Success();

            var check = await CheckCodeAsync(user, ConfirmTokenName, code);
            if (!check.Result.Succeeded)
                return check.Result;

            user.EmailConfirmed = true;
            var update = await _userManager.UpdateAsync(user);
            if (!update.Succeeded)
                return ServiceResult.Fail(update.Errors.Select(e => e.Description));
            await _userManager.RemoveAuthenticationTokenAsync(user, TokenProvider, ConfirmTokenName);

            // The email just became confirmed: if it's a doctor and the phone is confirmed too, tell the admins
            await _notifications.NotifyAdminsIfDoctorReadyForReviewAsync(userId);
            return ServiceResult.Success();
        }

        // ---------------- Settings: change the email ----------------

        public async Task<ServiceResult> SendChangeCodeAsync(string userId, string newEmail)
        {
            newEmail = (newEmail ?? string.Empty).Trim();
            if (!ContactFormat.LooksLikeEmail(newEmail))
                return ServiceResult.Fail("Enter a valid email address.");

            var user = await _userManager.FindByIdAsync(userId);
            if (user is null)
                return ServiceResult.Fail("Account not found.");
            if (string.Equals(user.Email, newEmail, StringComparison.OrdinalIgnoreCase))
                return ServiceResult.Fail("This is already your email.");
            if (await _userManager.FindByEmailAsync(newEmail) is not null)
                return ServiceResult.Fail("An account with this email already exists.");

            // The current email stays active; the code goes to the new email
            return await SendAsync(user, ChangeTokenName, newEmail,
                "Confirm your new MediCare email",
                "Confirm your new email",
                "Enter this code in MediCare Settings to use this address for your account. Your current email stays active until you confirm.");
        }

        public async Task<ServiceResult> ResendChangeCodeAsync(string userId)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user is null)
                return ServiceResult.Fail("Account not found.");

            var stored = await ReadAsync(user, ChangeTokenName);
            if (stored is null)
                return ServiceResult.Fail("There is no email waiting for verification.");

            return await SendChangeCodeAsync(userId, stored.Target);
        }

        public async Task<ServiceResult> VerifyChangeCodeAsync(string userId, string code)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user is null)
                return ServiceResult.Fail("Account not found.");

            var check = await CheckCodeAsync(user, ChangeTokenName, code);
            if (!check.Result.Succeeded)
                return check.Result;

            var newEmail = check.Stored!.Target;
            var owner = await _userManager.FindByEmailAsync(newEmail);
            if (owner is not null && owner.Id != user.Id)
                return ServiceResult.Fail("An account with this email already exists.");

            // Email and user name (UserName = Email) change together, and the new email is confirmed by the code
            await using var transaction = await _db.Database.BeginTransactionAsync();
            var setEmail = await _userManager.SetEmailAsync(user, newEmail);
            if (!setEmail.Succeeded)
                return ServiceResult.Fail(setEmail.Errors.Select(e => e.Description));

            user.EmailConfirmed = true;
            var rename = await _userManager.SetUserNameAsync(user, newEmail); // also saves EmailConfirmed
            if (!rename.Succeeded)
                return ServiceResult.Fail(rename.Errors.Select(e => e.Description));

            await _userManager.RemoveAuthenticationTokenAsync(user, TokenProvider, ChangeTokenName);
            await transaction.CommitAsync();
            return ServiceResult.Success();
        }

        // ---------------- Info for the pages ----------------

        public async Task<(string? TargetEmail, int ResendInSeconds)> GetActiveCodeInfoAsync(string userId, bool emailChange)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user is null)
                return (null, 0);

            var stored = await ReadAsync(user, emailChange ? ChangeTokenName : ConfirmTokenName);
            if (stored is null || stored.ExpiresAtUtc <= DateTimeOffset.UtcNow)
                return (null, 0);

            var elapsed = (DateTimeOffset.UtcNow - stored.CreatedAtUtc).TotalSeconds;
            var wait = (int)Math.Ceiling(Math.Max(0, ResendCooldownSeconds - elapsed));
            return (stored.Target, wait);
        }

        // ---------------- Shared ----------------

        private async Task<ServiceResult> SendAsync(ApplicationUser user, string tokenName, string targetEmail,
            string subject, string heading, string message)
        {
            var now = DateTimeOffset.UtcNow;
            var existing = await ReadAsync(user, tokenName);
            if (existing is not null && (now - existing.CreatedAtUtc).TotalSeconds < ResendCooldownSeconds)
                return ServiceResult.Fail("Please wait a minute before requesting a new code.");

            var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

            // A new code replaces the old one (one active code per user and purpose)
            var stored = new StoredCode
            {
                Hash = Hash(user.Id, tokenName, targetEmail, code),
                Target = targetEmail,
                CreatedAtUtc = now,
                ExpiresAtUtc = now.AddMinutes(CodeLifetimeMinutes),
                FailedAttempts = 0
            };
            await WriteAsync(user, tokenName, stored);

            var sent = await _email.SendAsync(targetEmail, subject,
                EmailTemplates.CodeEmail(user.FullName, heading, message, code,
                    $"This code expires in {CodeLifetimeMinutes} minutes. If you didn't request it, you can ignore this email."));
            if (!sent)
            {
                await _userManager.RemoveAuthenticationTokenAsync(user, TokenProvider, tokenName);
                return ServiceResult.Fail("We couldn't send the email. Please try again later.");
            }
            return ServiceResult.Success();
        }

        private async Task<(ServiceResult Result, StoredCode? Stored)> CheckCodeAsync(ApplicationUser user, string tokenName, string code)
        {
            code = new string((code ?? string.Empty).Where(char.IsDigit).ToArray());
            if (code.Length != 6)
                return (ServiceResult.Fail("Enter the 6-digit code."), null);

            var stored = await ReadAsync(user, tokenName);
            if (stored is null)
                return (ServiceResult.Fail("No active code. Please request a new one."), null);
            if (stored.ExpiresAtUtc <= DateTimeOffset.UtcNow)
                return (ServiceResult.Fail("This code has expired. Please request a new one."), null);
            if (stored.FailedAttempts >= MaxFailedAttempts)
                return (ServiceResult.Fail("Too many incorrect attempts. Please request a new code."), null);

            var expected = Convert.FromHexString(stored.Hash);
            var actual = Convert.FromHexString(Hash(user.Id, tokenName, stored.Target, code));
            if (!CryptographicOperations.FixedTimeEquals(expected, actual))
            {
                stored.FailedAttempts++;
                await WriteAsync(user, tokenName, stored);
                return (stored.FailedAttempts >= MaxFailedAttempts
                    ? ServiceResult.Fail("Too many incorrect attempts. Please request a new code.")
                    : ServiceResult.Fail("Incorrect code. Please try again."), null);
            }

            return (ServiceResult.Success(), stored);
        }

        private async Task<StoredCode?> ReadAsync(ApplicationUser user, string tokenName)
        {
            var value = await _userManager.GetAuthenticationTokenAsync(user, TokenProvider, tokenName);
            if (string.IsNullOrEmpty(value))
                return null;
            try
            {
                return JsonSerializer.Deserialize<StoredCode>(value);
            }
            catch (JsonException)
            {
                return null; // A broken row counts as "no code"; the next send replaces it
            }
        }

        private Task WriteAsync(ApplicationUser user, string tokenName, StoredCode stored) =>
            _userManager.SetAuthenticationTokenAsync(user, TokenProvider, tokenName, JsonSerializer.Serialize(stored));

        // The hash is tied to the user, the purpose and the target email
        private static string Hash(string userId, string tokenName, string targetEmail, string code) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
                $"{userId}:{tokenName}:{targetEmail.ToUpperInvariant()}:{code}")));

        // Stored as JSON in AspNetUserTokens.Value
        private sealed class StoredCode
        {
            public string Hash { get; set; } = string.Empty;
            public string Target { get; set; } = string.Empty;
            public DateTimeOffset CreatedAtUtc { get; set; }
            public DateTimeOffset ExpiresAtUtc { get; set; }
            public int FailedAttempts { get; set; }
        }
    }
}
