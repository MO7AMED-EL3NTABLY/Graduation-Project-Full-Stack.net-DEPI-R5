using Microsoft.EntityFrameworkCore;
using MVC.BLL.Common;
using MVC.BLL.DTOs.Prescriptions;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Entities.Prescriptions;
using MVC.DAL.Enums;

namespace MVC.BLL.Services.Prescriptions
{
    // Patient - Medications page (Figma P08). Dose logs are the patient's own self-report (§8.5):
    // only the patient taps Taken, a dose never tapped stays Pending, and doctors never see them
    public class MedicationService : IMedicationService
    {
        private readonly MediCareDbContext _db;

        public MedicationService(MediCareDbContext db) => _db = db;

        public async Task<MedicationDayDto> GetDayAsync(string patientId, DateOnly? date)
        {
            var nowUtc = DateTimeOffset.UtcNow;
            var today = DateOnly.FromDateTime(CairoTime.Now(nowUtc));
            var day = date ?? today;

            // Week strip: Sunday..Saturday (Figma)
            var weekStart = day.AddDays(-(int)day.DayOfWeek);
            var weekDays = Enumerable.Range(0, 7).Select(i => weekStart.AddDays(i)).ToList();

            // Cairo day boundaries as UTC instants
            var weekFromUtc = CairoTime.ToUtc(weekStart, TimeOnly.MinValue);
            var weekToUtc = CairoTime.ToUtc(weekStart.AddDays(7), TimeOnly.MinValue);
            var dayFromUtc = CairoTime.ToUtc(day, TimeOnly.MinValue);
            var dayToUtc = CairoTime.ToUtc(day.AddDays(1), TimeOnly.MinValue);
            var todayEndUtc = CairoTime.ToUtc(today.AddDays(1), TimeOnly.MinValue);

            var weekTimes = await PatientDoses(patientId, nowUtc)
                .Where(l => l.ScheduledAtUtc >= weekFromUtc && l.ScheduledAtUtc < weekToUtc)
                .Select(l => l.ScheduledAtUtc)
                .ToListAsync();

            var doses = await PatientDoses(patientId, nowUtc)
                .Where(l => l.ScheduledAtUtc >= dayFromUtc && l.ScheduledAtUtc < dayToUtc)
                .OrderBy(l => l.ScheduledAtUtc)
                .Select(l => new
                {
                    l.MedicationDoseLogId,
                    l.PrescriptionMedicine.MedicineName,
                    l.PrescriptionMedicine.Dose,
                    l.PrescriptionMedicine.Prescription.Diagnosis,
                    l.ScheduledAtUtc,
                    l.Status
                })
                .ToListAsync();

            var upcoming = day != today ? new List<UpcomingReminderDto>() : (await _db.Reminders
                .Where(r => r.PrescriptionMedicineId != null
                            && r.Status == ReminderStatus.Pending
                            && r.DueAtUtc > nowUtc
                            && r.DueAtUtc < todayEndUtc
                            && r.PrescriptionMedicine!.Prescription.Appointment.PatientId == patientId)
                .OrderBy(r => r.DueAtUtc)
                .Select(r => new { r.PrescriptionMedicine!.MedicineName, r.PrescriptionMedicine.Dose, r.DueAtUtc })
                .ToListAsync())
                .Select(r => new UpcomingReminderDto { MedicineName = r.MedicineName, Dose = r.Dose, Time = CairoTimeOf(r.DueAtUtc) })
                .ToList();

            var prefs = await _db.NotificationPreferences
                .Where(p => p.UserId == patientId && p.EventType == NotificationEventType.MedicationReminder)
                .ToDictionaryAsync(p => p.Channel, p => p.IsEnabled);
            bool On(NotificationChannel c, bool byDefault) => prefs.TryGetValue(c, out var on) ? on : byDefault;

            return new MedicationDayDto
            {
                Date = day,
                Today = today,
                WeekDays = weekDays,
                DaysWithDoses = weekTimes.Select(t => DateOnly.FromDateTime(CairoTime.Now(t))).Distinct().ToList(),
                Doses = doses.Select(d => new DoseDto
                {
                    MedicationDoseLogId = d.MedicationDoseLogId,
                    MedicineName = d.MedicineName,
                    Dose = d.Dose,
                    Diagnosis = d.Diagnosis,
                    Time = CairoTimeOf(d.ScheduledAtUtc),
                    Status = d.Status,
                    CanMarkTaken = d.Status == DoseLogStatus.Pending && day <= today
                }).ToList(),
                UpcomingToday = upcoming,
                EmailReminders = On(NotificationChannel.Email, true),
                SmsReminders = On(NotificationChannel.SMS, false),
                InAppReminders = On(NotificationChannel.InApp, true)
            };
        }

        // Pending -> Taken with the tap time. Only the patient's own dose, not on a future day (D-04 #9)
        public async Task<ServiceResult> MarkTakenAsync(string patientId, Guid doseLogId)
        {
            var nowUtc = DateTimeOffset.UtcNow;
            var endOfTodayUtc = CairoTime.ToUtc(DateOnly.FromDateTime(CairoTime.Now(nowUtc)).AddDays(1), TimeOnly.MinValue);

            var updated = await PatientDoses(patientId, nowUtc)
                .Where(l => l.MedicationDoseLogId == doseLogId
                            && l.Status == DoseLogStatus.Pending
                            && l.ScheduledAtUtc < endOfTodayUtc)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(l => l.Status, DoseLogStatus.Taken)
                    .SetProperty(l => l.TakenAtUtc, nowUtc));

            return updated == 1 ? ServiceResult.Success() : ServiceResult.Fail("This dose can't be marked as taken.");
        }

        // The patient's non-cancelled doses on prescriptions that are still shown (§8.3)
        private IQueryable<MedicationDoseLog> PatientDoses(string patientId, DateTimeOffset nowUtc) =>
            _db.MedicationDoseLogs.Where(l =>
                l.Status != DoseLogStatus.Cancelled
                && l.PrescriptionMedicine.Prescription.Appointment.PatientId == patientId
                && (l.PrescriptionMedicine.Prescription.VisibleUntilUtc == null
                    || l.PrescriptionMedicine.Prescription.VisibleUntilUtc > nowUtc));

        private static TimeOnly CairoTimeOf(DateTimeOffset utc) => TimeOnly.FromDateTime(CairoTime.Now(utc));
    }
}
