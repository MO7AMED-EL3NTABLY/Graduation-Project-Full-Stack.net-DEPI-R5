using System.Net;
using MVC.BLL.Interfaces;

namespace MVC.BLL.Services.Infrastructure
{
    // Notification emails go through the same email sender as the accounts module:
    // real SMTP when the Smtp section exists, or the log in Development
    // (before this, notification emails were always only written to the log)
    public class EmailNotificationSender : IMediCareEmailSender
    {
        private readonly IEmailSender _email;

        public EmailNotificationSender(IEmailSender email)
        {
            _email = email;
        }

        public async Task SendEmailAsync(string toEmail, string subject, string body, CancellationToken cancellationToken = default)
        {
            // The SMTP sender sends HTML, so the text is encoded and the new lines are kept
            var html = $"<div style=\"font-family:Arial,sans-serif;font-size:15px;line-height:1.6\">" +
                       $"<h3 style=\"margin:0 0 8px\">{WebUtility.HtmlEncode(subject)}</h3>" +
                       $"<p style=\"margin:0\">{WebUtility.HtmlEncode(body).Replace("\n", "<br>")}</p></div>";

            var sent = await _email.SendAsync(toEmail, subject, html);
            if (!sent)
                throw new InvalidOperationException("The mail server did not accept the notification email."); // The worker retries (max 3)
        }
    }
}
