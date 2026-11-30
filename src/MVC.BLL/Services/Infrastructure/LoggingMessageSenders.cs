using Microsoft.Extensions.Logging;
using MVC.BLL.Interfaces;

namespace MVC.BLL.Services.Infrastructure
{
    // Fake email sender for development only: writes the message (and its link) to the log instead of sending it
    // Must not be used in production because it writes links and codes to the log
    public class LoggingEmailSender : IEmailSender
    {
        private readonly ILogger<LoggingEmailSender> _logger;

        public LoggingEmailSender(ILogger<LoggingEmailSender> logger)
        {
            _logger = logger;
        }

        public Task<bool> SendAsync(string toEmail, string subject, string body)
        {
            _logger.LogWarning("[FAKE EMAIL] To: {To} | Subject: {Subject}\n{Body}", toEmail, subject, body);
            return Task.FromResult(true);
        }
    }

    // Fake SMS sender until a real SMS provider is connected.
    // Development: writes the number and the message (with its code) to the log so the flows can be tested.
    // Anywhere else: writes only the masked number - never the code or the text (OTP codes and medical
    // notification text must not end up in log files)
    public class LoggingSmsSender : ISmsSender
    {
        private readonly ILogger<LoggingSmsSender> _logger;
        private readonly bool _logMessageText;

        public LoggingSmsSender(ILogger<LoggingSmsSender> logger, bool logMessageText)
        {
            _logger = logger;
            _logMessageText = logMessageText;
        }

        public Task SendAsync(string toPhoneNumber, string message)
        {
            if (_logMessageText)
                _logger.LogWarning("[FAKE SMS] To: {To} | {Message}", toPhoneNumber, message);
            else
                _logger.LogWarning("[FAKE SMS] Not sent (no SMS provider). To: {To}", MVC.BLL.Common.ContactFormat.MaskPhone(toPhoneNumber));
            return Task.CompletedTask;
        }
    }
}
