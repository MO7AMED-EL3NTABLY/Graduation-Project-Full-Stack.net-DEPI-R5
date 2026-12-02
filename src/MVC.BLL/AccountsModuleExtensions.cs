using Microsoft.Extensions.DependencyInjection;
using MVC.BLL.Interfaces;
using MVC.BLL.Services.Accounts;
using MVC.BLL.Services.Infrastructure;

namespace MVC.BLL
{
    // Registers the Module 1 (Accounts) services in DI - one line in Program.cs
    public static class AccountsModuleExtensions
    {
        // isDevelopment: only Development may write SMS codes/text to the log
        public static IServiceCollection AddAccountsModule(this IServiceCollection services, string uploadsRootPath, bool isDevelopment)
        {
            services.AddMemoryCache();

            // Protected files outside wwwroot
            services.AddSingleton(new FileStorageOptions { RootPath = uploadsRootPath });
            services.AddSingleton<IFileStorage, LocalFileStorage>();

            // Email sender is registered in Program.cs (SMTP, or the Fake one in Development only)
            // Fake: SMS is written to the log until it is connected to a real provider.
            // Outside Development the code/text is never logged (only the masked number), so OTP codes
            // and medical notification text can't leak through the log files
            services.AddSingleton<ISmsSender>(sp => new LoggingSmsSender(
                sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<LoggingSmsSender>>(),
                logMessageText: isDevelopment));

            services.AddScoped<IPhoneVerificationService, PhoneVerificationService>();
            services.AddScoped<IEmailVerificationService, EmailVerificationService>();
            services.AddScoped<IAccountService, AccountService>();
            services.AddScoped<IPasswordResetService, PasswordResetService>();
            services.AddScoped<IAccountSettingsService, AccountSettingsService>();
            services.AddScoped<IDoctorProfileService, DoctorProfileService>();
            services.AddScoped<IDoctorApprovalService, DoctorApprovalService>();
            services.AddScoped<IProfileChangeRequestService, ProfileChangeRequestService>();
            services.AddScoped<IFileAccessService, FileAccessService>();

            return services;
        }
    }
}
