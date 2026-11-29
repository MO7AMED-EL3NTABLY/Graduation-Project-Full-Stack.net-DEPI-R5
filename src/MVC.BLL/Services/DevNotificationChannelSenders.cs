using Microsoft.Extensions.Logging;
using MVC.BLL.Interfaces;

namespace MVC.BLL.Services
{
    // تنفيذ مبدئي آمن للتطوير (بيسجّل عملية الإرسال في الـ Log لحد ربط مزود SMTP/SMS الحقيقي)
    public class DevNotificationChannelSenders : IMediCareEmailSender, IMediCareSmsSender
    {
        private readonly ILogger<DevNotificationChannelSenders> _logger;

        public DevNotificationChannelSenders(ILogger<DevNotificationChannelSenders> logger)
        {
            _logger = logger;
        }

        public Task SendEmailAsync(string toEmail, string subject, string body, CancellationToken cancellationToken = default)
        {
            _logger.LogInformation("[MediCare Email] Sent to {Email} | Subject: {Subject}", toEmail, subject);
            return Task.CompletedTask;
        }

        public Task SendSmsAsync(string toPhoneNumber, string message, CancellationToken cancellationToken = default)
        {
            _logger.LogInformation("[MediCare SMS] Sent to {Phone}", toPhoneNumber);
            return Task.CompletedTask;
        }
    }
}