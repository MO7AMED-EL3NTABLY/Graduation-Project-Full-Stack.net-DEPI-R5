using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;
using MVC.BLL;
using MVC.BLL.AI;
using MVC.BLL.Interfaces;
using MVC.BLL.Services;
using MVC.BLL.Services.AI;
using MVC.BLL.Services.Infrastructure;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Entities.Accounts;
using MVC.DAL.Seeding;
using MVC.PL.Security;
using System.Globalization;
using System.Net.Mail;
using Microsoft.AspNetCore.HttpOverrides;
namespace MVC.PL
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // Add services to the container.
            builder.Services.AddControllersWithViews(options =>
                {
                    // A doctor who isn't approved yet can only open Profile / Settings / Support / Notifications
                    options.Filters.Add<MVC.PL.Security.DoctorApprovalGateFilter>();
                })
                // Validation messages are translated from the same SharedResource file
                .AddDataAnnotationsLocalization(options =>
                    options.DataAnnotationLocalizerProvider = (_, factory) => factory.Create(typeof(SharedResource)));

            // Localization: Arabic texts live in Resources/SharedResource.ar.resx
            builder.Services.AddLocalization(options => options.ResourcesPath = "Resources");

            // Database - MediCareDbContext on SQL Server
            builder.Services.AddDbContext<MediCareDbContext>(options =>
                options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

            // Identity - المستخدمين والـ Roles (Patient, Doctor, Admin)
            // Identity - users and roles (Patient, Doctor, Admin)
            builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
            {
                options.User.RequireUniqueEmail = true;                            // Email is required for every account
                options.Lockout.MaxFailedAccessAttempts = 5;                       // 5 failed sign-in attempts in a row
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15); // Lock the account for 15 minutes

                // Password rules from Figma: 8 characters + upper and lower case + a digit
                options.Password.RequiredLength = 8;
                options.Password.RequireNonAlphanumeric = false;

                // Password reset link is valid for 1 hour (email confirmation stays 24 hours)
                options.Tokens.PasswordResetTokenProvider = PasswordResetTokenProvider<ApplicationUser>.ProviderName;
            })
            .AddEntityFrameworkStores<MediCareDbContext>()
            .AddDefaultTokenProviders()
            .AddTokenProvider<PasswordResetTokenProvider<ApplicationUser>>(PasswordResetTokenProvider<ApplicationUser>.ProviderName)
            .AddClaimsPrincipalFactory<AppClaimsPrincipalFactory>(); // Adds FullName to the claims

            // Sign in with Google (optional): works only when the keys exist in User Secrets
            //   dotnet user-secrets set "Authentication:Google:ClientId" "..."
            //   dotnet user-secrets set "Authentication:Google:ClientSecret" "..."
            // Without the keys the app runs normally and the Google button is hidden
            var googleClientId = builder.Configuration["Authentication:Google:ClientId"];
            var googleClientSecret = builder.Configuration["Authentication:Google:ClientSecret"];
            if (!string.IsNullOrWhiteSpace(googleClientId) && !string.IsNullOrWhiteSpace(googleClientSecret))
            {
                builder.Services.AddAuthentication().AddGoogle(options =>
                {
                    options.ClientId = googleClientId;
                    options.ClientSecret = googleClientSecret;
                    options.SignInScheme = IdentityConstants.ExternalScheme; // Identity's temporary external cookie
                    options.CorrelationCookie.SameSite = SameSiteMode.Lax;
                    options.CorrelationCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
                });
            }

            // Login and access-denied pages (built in the Accounts module)
            builder.Services.ConfigureApplicationCookie(options =>
            {
                options.LoginPath = "/Account/Login";
                options.AccessDeniedPath = "/Account/AccessDenied";
            });


            // ===== Business services (BLL) - one line per module =====
            // Module 1 (Accounts): services + protected files outside wwwroot + SMS (Fake - written to the log)
            builder.Services.AddAccountsModule(Path.Combine(builder.Environment.ContentRootPath, "App_Data", "uploads"), builder.Environment.IsDevelopment());
            builder.Services.AddSingleton<AccountFlowProtector>();
            // Module 2 (Specialties, Clinics, Shifts)
            builder.Services.AddClinicsModule();
            // Module 3 (Doctor discovery, Booking, Appointments, Reviews)
            builder.Services.AddBookingModule();
            // Module 4 (Prescriptions & Medical Profile)
            builder.Services.AddPrescriptionsModule();
            // Modules 5 + 6 (Chat, Notifications, Reminders, Support)
            builder.Services.AddCommunicationsModule();

            // Module 8 (AI) - Groq key from User Secrets:  dotnet user-secrets set "Groq:ApiKey" "..."
            builder.Services.AddOptions<GroqOptions>()
                .Bind(builder.Configuration.GetSection("Groq"))
                .Validate(o => !string.IsNullOrWhiteSpace(o.ApiKey),
                    "Groq:ApiKey is required.")
                .ValidateOnStart();

            builder.Services.AddHttpClient<IGroqAIService, GroqAIService>(client => client.Timeout = TimeSpan.FromSeconds(60));
            builder.Services.AddScoped<IAIAssistantService, AIAssistantService>(); // Ask AI on Medicine + report explanation
            builder.Services.AddScoped<IEmergencyAIService, EmergencyAIService>(); // Emergency Assistant
            builder.Services.AddAIRateLimiting(); // 20/hour (medicine + reports), 30/hour (emergency) per user - Design Doc §4.4
            builder.Services.AddSignalR();

            // ===== Background workers (all in MVC.PL/BackgroundServices) =====
            builder.Services.AddHostedService<MVC.PL.BackgroundServices.AppointmentMaintenanceWorker>(); // Expired holds + Missed at day end
            builder.Services.AddHostedService<MVC.PL.BackgroundServices.ReminderWorker>();               // Appointment + medication reminders
            builder.Services.AddHostedService<MVC.PL.BackgroundServices.NotificationDeliveryWorker>();   // Email/SMS after commit (3 attempts)
            builder.Services.AddHostedService<MVC.PL.BackgroundServices.PrescriptionLifecycleWorker>();  // Medicine/prescription end + PrescriptionExpiring

            // Email:
            // - Smtp section exists (User Secrets / environment) -> real SMTP, and every setting is validated at startup
            // - No Smtp section + Development -> Fake sender that writes the message (and its link) to the log
            // - No Smtp section outside Development -> the app refuses to start (links must never go to the log)
            var smtpSection = builder.Configuration.GetSection("Smtp");
            if (smtpSection.Exists())
            {
                builder.Services.AddOptions<SmtpOptions>()
                    .Bind(smtpSection)
                    .Validate(o => !string.IsNullOrWhiteSpace(o.Host), "Smtp:Host is required.")
                    .Validate(o => o.Port is > 0 and <= 65535, "Smtp:Port must be between 1 and 65535.")
                    .Validate(o => MailAddress.TryCreate(o.Username, out _), "Smtp:Username must be a valid email address (it is used as the sender).")
                    .Validate(o => !string.IsNullOrWhiteSpace(o.Password), "Smtp:Password is required.")
                    .Validate(o => !string.IsNullOrWhiteSpace(o.FromName), "Smtp:FromName is required.")
                    .ValidateOnStart(); // A wrong setting stops the app at startup, not at the first registration
                builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
            }
            else if (builder.Environment.IsDevelopment())
            {
                builder.Services.AddSingleton<IEmailSender, LoggingEmailSender>();
            }
            else
            {
                throw new InvalidOperationException(
                    "The Smtp section is missing. The fake email sender (which logs links) is allowed only in Development.");
            }

            var app = builder.Build();

            // Seed: the three roles and the first Admin account
            using (var scope = app.Services.CreateScope())
            {
                var services = scope.ServiceProvider;
                var seedAdmin = builder.Configuration.GetSection("SeedAdmin");

                IdentitySeeder.SeedAsync(
                    services.GetRequiredService<MediCareDbContext>(),
                    services.GetRequiredService<UserManager<ApplicationUser>>(),
                    services.GetRequiredService<RoleManager<IdentityRole>>(),
                    seedAdmin["Email"],
                    seedAdmin["Password"],
                    seedAdmin["FullName"])
                    .GetAwaiter().GetResult();
            }

            var forwardedOptions = new ForwardedHeadersOptions
            {
                ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
            };
            forwardedOptions.KnownNetworks.Clear();
            forwardedOptions.KnownProxies.Clear();
            app.UseForwardedHeaders(forwardedOptions);

            // Configure the HTTP request pipeline.
            if (!app.Environment.IsDevelopment())
            {
                app.UseExceptionHandler("/Home/Error");
                // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
                app.UseHsts();
            }

            app.UseHttpsRedirection();
            app.UseStaticFiles();

            // Language: English (default) or Arabic - ar-EG so dates stay Gregorian
            var supportedCultures = new[] { new CultureInfo("en-US"), new CultureInfo("ar-EG") };
            app.UseRequestLocalization(new RequestLocalizationOptions
            {
                DefaultRequestCulture = new RequestCulture("en-US"),
                SupportedCultures = supportedCultures,
                SupportedUICultures = supportedCultures,
                RequestCultureProviders = new IRequestCultureProvider[]
    {
        new QueryStringRequestCultureProvider(),
        new CookieRequestCultureProvider()
    }
            });
            app.UseStatusCodePagesWithReExecute("/Home/Error", "?statusCode={0}");
            app.UseRouting();

            app.UseAuthentication(); // Must come before UseAuthorization
            app.UseAuthorization();
            app.UseRateLimiter(); // Module 8 - AI request limits per user (after authentication so the user is known)

            // The Areas route (Patient / Doctor / Admin) must come before the default route
            app.MapControllerRoute(
                name: "areas",
                pattern: "{area:exists}/{controller=Home}/{action=Index}/{id?}");

            app.MapControllerRoute(
                name: "default",
                pattern: "{controller=Home}/{action=Index}/{id?}");

            app.MapHub<MVC.PL.Hubs.ChatHub>("/hubs/chat");
            app.MapHub<MVC.PL.Hubs.SupportHub>("/hubs/support");

            app.Run();
        }
    }
}
