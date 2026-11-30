using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MVC.BLL.Interfaces
{
    // عقد تذكيرات المواعيد - عضو 3 (الحجوزات) هيحقن الواجهة دي في شغله
    public interface IReminderService
    {
        // لعضو 3: جدولة تذكير ميعاد بعد تأكيد الحجز (قبل 24 ساعة أو فوري لو أقل من 24 ساعة)
        Task ScheduleAppointmentReminderAsync(
            Guid appointmentId,
            string patientId,
            DateTimeOffset appointmentStartUtc,
            DateTimeOffset confirmedAtUtc,
            bool saveChanges = true,
            CancellationToken cancellationToken = default);

        // لعضو 3: إلغاء تذكير ميعاد (بيتحول Cancelled ويفضل محفوظ في الجدول)
        Task CancelAppointmentReminderAsync(
            Guid appointmentId,
            bool saveChanges = true,
            CancellationToken cancellationToken = default);

        // لعضو 3: عند نجاح تغيير الميعاد (Reschedule) - مسح التذكيرات والإشعارات القديمة وجدولة الجديد
        Task ReplaceAppointmentReminderOnRescheduleAsync(
            Guid appointmentId,
            string patientId,
            DateTimeOffset newAppointmentStartUtc,
            DateTimeOffset rescheduledAtUtc,
            bool saveChanges = true,
            CancellationToken cancellationToken = default);

        // تذكيرات الأدوية مش هنا: PrescriptionService (موديول 4) بيعملها مع الـ DoseLogs في نفس الـ Transaction
        // وبيلغيها عند الإيقاف/التجديد/الإنهاء (قرار D-04 #2)
    }
}