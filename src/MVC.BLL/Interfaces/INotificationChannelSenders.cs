using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MVC.BLL.Interfaces
{
    // واجهة إرسال الإيميل (عشان نقدر نبدّل المزود لاحقاً بسهولة بدون تعديل الـ Worker)
    public interface IMediCareEmailSender
    {
        Task SendEmailAsync(string toEmail, string subject, string body, CancellationToken cancellationToken = default);
    }

    // واجهة إرسال رسائل SMS
    public interface IMediCareSmsSender
    {
        Task SendSmsAsync(string toPhoneNumber, string message, CancellationToken cancellationToken = default);
    }
}