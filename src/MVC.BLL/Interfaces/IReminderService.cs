using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MVC.BLL.Interfaces
{
    // عقد التذكيرات - عضو 3 (الحجوزات) وعضو 4 (الأدوية) هيحقنوا الواجهة دي في شغلهم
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

        // لعضو 4: جدولة تذكيرات جرعات دواء معين
        Task ScheduleMedicationRemindersAsync(
            Guid prescriptionMedicineId,
            IReadOnlyList<DateTimeOffset> dueTimesUtc,
            bool saveChanges = true,
            CancellationToken cancellationToken = default);

        // لعضو 4: إلغاء التذكيرات القادمة لدواء تم إيقافه أو روشتة تم إنهاؤها/تجديدها
        Task CancelPendingMedicationRemindersAsync(
            Guid prescriptionMedicineId,
            bool saveChanges = true,
            CancellationToken cancellationToken = default);
    }
}