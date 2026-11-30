using Microsoft.Extensions.DependencyInjection;
using MVC.BLL.Interfaces;
using MVC.BLL.Services;

namespace MVC.BLL
{
    // Registers the Module 5 (Chat) and Module 6 (Notifications, Reminders, Support) services in DI - one line in Program.cs.
    // Email/SMS delivery uses the same IEmailSender / ISmsSender as the accounts module.
    // The background workers (ReminderWorker, NotificationDeliveryWorker) are registered in Program.cs (they live in the PL).
    public static class CommunicationsModuleExtensions
    {
        public static IServiceCollection AddCommunicationsModule(this IServiceCollection services)
        {
            services.AddScoped<INotificationService, NotificationService>();
            services.AddScoped<IReminderService, ReminderService>();
            services.AddScoped<IChatService, ChatService>();
            services.AddScoped<ISupportService, SupportService>();
            return services;
        }
    }
}
