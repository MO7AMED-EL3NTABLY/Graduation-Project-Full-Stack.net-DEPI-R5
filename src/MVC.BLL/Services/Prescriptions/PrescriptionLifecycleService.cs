using Microsoft.EntityFrameworkCore;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Enums;
using MVC.BLL.DTOs.Notifications;
using MVC.BLL.Interfaces;

namespace MVC.BLL.Services.Prescriptions
{
    // Background rules of Module 4 (Design Doc §8.3, §8.5 and the workers section). Run on a timer; idempotent:
    // running it twice, or after a restart, never changes a result or creates a duplicate notification.
    //  1) A medicine whose last dose has passed becomes Stopped.
    //  2) A prescription whose last medicine ended becomes Finished (the end = its last dose).
    //     NonChronic: 7-day grace period, then PrescriptionExpiring, then hidden 3 days later
    //     (VisibleUntilUtc = end + 10 days). A Renew during the grace period clears VisibleUntilUtc.
    //  3) PrescriptionExpiring is sent once, when the grace period of a naturally ended NonChronic prescription is over.
    public class PrescriptionLifecycleService : IPrescriptionLifecycleService
    {
        private static readonly TimeSpan GracePeriod = TimeSpan.FromDays(7);
        private static readonly TimeSpan HideAfterNotice = TimeSpan.FromDays(3);

        private readonly MediCareDbContext _db;
        private readonly INotificationService _notifications;

        public PrescriptionLifecycleService(MediCareDbContext db, INotificationService notifications)
        {
            _db = db;
            _notifications = notifications;
        }

        public async Task RunAsync(CancellationToken cancellationToken)
        {
            var nowUtc = DateTimeOffset.UtcNow;
            await StopEndedMedicinesAsync(nowUtc, cancellationToken);
            await FinishEndedPrescriptionsAsync(nowUtc, cancellationToken);
            await SendExpiringNoticesAsync(nowUtc, cancellationToken);
        }

        // 1) Active medicine with no Pending/Taken dose after now -> Stopped
        private Task StopEndedMedicinesAsync(DateTimeOffset nowUtc, CancellationToken ct) =>
            _db.PrescriptionMedicines
                .Where(m => m.Status == PrescriptionMedicineStatus.Active
                            && !m.DoseLogs.Any(l => l.Status != DoseLogStatus.Cancelled && l.ScheduledAtUtc > nowUtc))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(m => m.Status, PrescriptionMedicineStatus.Stopped)
                    .SetProperty(m => m.StoppedAtUtc, nowUtc), ct);

        // 2) Active prescription with medicines, none still active -> Finished at its last dose
        private async Task FinishEndedPrescriptionsAsync(DateTimeOffset nowUtc, CancellationToken ct)
        {
            var ended = await _db.Prescriptions
                .Where(p => p.Status == PrescriptionStatus.Active
                            && p.Medicines.Any()
                            && !p.Medicines.Any(m => m.Status == PrescriptionMedicineStatus.Active))
                .Select(p => new
                {
                    p.PrescriptionId,
                    p.TreatmentType,
                    LastDose = p.Medicines.SelectMany(m => m.DoseLogs)
                        .Where(l => l.Status != DoseLogStatus.Cancelled)
                        .Max(l => (DateTimeOffset?)l.ScheduledAtUtc)
                })
                .ToListAsync(ct);

            foreach (var p in ended)
            {
                var endUtc = p.LastDose is DateTimeOffset last && last < nowUtc ? last : nowUtc;
                DateTimeOffset? hideAt = p.TreatmentType == TreatmentType.NonChronic
                    ? endUtc + GracePeriod + HideAfterNotice
                    : null; // Chronic is never hidden

                // Only if it is still Active (a Finish or Renew may have happened meanwhile)
                await _db.Prescriptions
                    .Where(x => x.PrescriptionId == p.PrescriptionId && x.Status == PrescriptionStatus.Active)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.Status, PrescriptionStatus.Finished)
                        .SetProperty(x => x.FinishedAtUtc, endUtc)
                        .SetProperty(x => x.VisibleUntilUtc, hideAt), ct);
            }
        }

        // 3) Natural end + grace period over -> one PrescriptionExpiring notification.
        //    A natural end is told apart from a doctor's Finish (hidden 3 days later, no notice)
        //    by the gap between FinishedAtUtc and VisibleUntilUtc (10 days vs 3 days)
        private async Task SendExpiringNoticesAsync(DateTimeOffset nowUtc, CancellationToken ct)
        {
            var naturalGapDays = (GracePeriod + HideAfterNotice).TotalDays; // 10
            var graceOverBefore = nowUtc - GracePeriod;
            var due = await _db.Prescriptions
                .Where(p => p.TreatmentType == TreatmentType.NonChronic
                            && p.Status == PrescriptionStatus.Finished
                            && p.FinishedAtUtc != null && p.VisibleUntilUtc != null
                            && p.VisibleUntilUtc > nowUtc
                            && p.FinishedAtUtc.Value.AddDays(naturalGapDays) <= p.VisibleUntilUtc.Value
                            && p.FinishedAtUtc.Value <= graceOverBefore
                            && !p.Notifications.Any(n => n.EventType == NotificationEventType.PrescriptionExpiring))
                .Select(p => new { p.PrescriptionId, p.Appointment.PatientId, p.Diagnosis })
                .ToListAsync(ct);

            foreach (var p in due)
            {
                await _notifications.CreateAsync(new CreateNotificationDto
                {
                    UserId = p.PatientId,
                    EventType = NotificationEventType.PrescriptionExpiring,
                    Title = "Prescription will be removed soon",
                    Body = $"Your prescription \"{p.Diagnosis}\" ended and will be removed from the site in 3 days. Your doctor can renew it.",
                    PrescriptionId = p.PrescriptionId
                }, saveChanges: false, cancellationToken: ct);
            }
            if (due.Count > 0)
                await _db.SaveChangesAsync(ct);
        }
    }
}
