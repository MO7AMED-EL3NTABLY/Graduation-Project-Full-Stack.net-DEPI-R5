using Microsoft.EntityFrameworkCore;
using MVC.BLL.Common;
using MVC.BLL.DTOs.Notifications;
using MVC.BLL.DTOs.Prescriptions;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Entities.Chat;
using MVC.DAL.Entities.Notifications;
using MVC.DAL.Entities.Prescriptions;
using MVC.DAL.Enums;

namespace MVC.BLL.Services.Prescriptions
{
    // Module 4 - prescriptions the doctor creates and manages during a visit
    // Rules: Spec §8, Design Doc §8.2-8.5, Decision Log D-04
    // Every action (New / Renew / Finish) runs on today's visit; the first successful one completes it
    public class PrescriptionService : IPrescriptionService
    {
        private const int HideAfterFinishDays = 3; // Finished NonChronic prescriptions are hidden 3 days later (§8.3)

        private readonly MediCareDbContext _db;
        private readonly INotificationService _notifications;

        public PrescriptionService(MediCareDbContext db, INotificationService notifications)
        {
            _db = db;
            _notifications = notifications;
        }

        // ================= New Prescription =================

        public async Task<PrescriptionFormDto?> GetCreateFormAsync(string doctorUserId, Guid appointmentId)
        {
            var (visit, error) = await LoadVisitAsync(doctorUserId, appointmentId, DateTimeOffset.UtcNow);
            if (visit is null || error is not null)
                return null;

            var conditions = await VisibleConditions(doctorUserId, visit)
                .OrderBy(c => c.Name)
                .Select(c => new ConditionOptionDto
                {
                    PatientConditionId = c.PatientConditionId,
                    Name = c.Name,
                    CreatedByDoctorName = c.CreatedByDoctor.User.FullName,
                    IsMine = c.CreatedByDoctorId == doctorUserId
                })
                .ToListAsync();

            return new PrescriptionFormDto
            {
                AppointmentId = visit.AppointmentId,
                PatientName = visit.PatientName,
                AppointmentDate = visit.AppointmentDate,
                ShareMedicalProfile = visit.ShareMedicalProfile,
                Conditions = conditions
            };
        }

        public async Task<ServiceResult<Guid>> CreateAsync(string doctorUserId, CreatePrescriptionDto dto)
        {
            // 1) Form data (no database needed)
            var errors = ValidateNew(dto);
            if (errors.Count > 0)
                return ServiceResult<Guid>.Fail(errors);

            var nowUtc = DateTimeOffset.UtcNow;

            // 2) Today's visit with this doctor
            var (visit, error) = await LoadVisitAsync(doctorUserId, dto.AppointmentId, nowUtc);
            if (visit is null || error is not null)
                return ServiceResult<Guid>.Fail(error ?? "Appointment not found.");

            // 3) Existing conditions: the patient's, visible to this doctor
            var existingConditionIds = dto.ExistingConditionIds.Distinct().ToList();
            if (existingConditionIds.Count > 0)
            {
                var foundCount = await VisibleConditions(doctorUserId, visit)
                    .CountAsync(c => existingConditionIds.Contains(c.PatientConditionId));
                if (foundCount != existingConditionIds.Count)
                    return ServiceResult<Guid>.Fail("A selected condition was not found for this patient.");

                // D-04 #4: same doctor + same condition + Active Chronic prescription -> Renew it instead
                var alreadyManaged = await _db.Prescriptions.AnyAsync(p =>
                    p.TreatmentType == TreatmentType.Chronic
                    && p.Status == PrescriptionStatus.Active
                    && p.Appointment.DoctorId == doctorUserId
                    && p.Appointment.PatientId == visit.PatientId
                    && p.PrescriptionConditions.Any(pc => existingConditionIds.Contains(pc.PatientConditionId)));
                if (alreadyManaged)
                    return ServiceResult<Guid>.Fail("This chronic condition already has an active prescription from you. Renew it instead.");
            }

            await using var transaction = await _db.Database.BeginTransactionAsync();

            // 4) Complete the visit (first action only)
            if (!await CompleteVisitAsync(visit, doctorUserId, nowUtc))
                return ServiceResult<Guid>.Fail("This visit was just updated. Reload the page and try again.");

            // 5) The prescription (AppointmentId = the visit that created it - never changes)
            var prescription = new Prescription
            {
                PrescriptionId = Guid.NewGuid(),
                AppointmentId = visit.AppointmentId,
                Diagnosis = dto.Diagnosis.Trim(),
                Complaint = dto.Complaint.Trim(),
                TreatmentNotes = string.IsNullOrWhiteSpace(dto.TreatmentNotes) ? null : dto.TreatmentNotes.Trim(),
                TreatmentType = dto.TreatmentType,
                Status = PrescriptionStatus.Active
            };
            _db.Prescriptions.Add(prescription);

            // 6) Medicines + daily times + dose logs + reminders for the whole duration
            foreach (var item in dto.Medicines)
            {
                var medicine = NewMedicine(item);
                prescription.Medicines.Add(medicine);
                ScheduleCourse(medicine, item.Times, item.DurationDays, nowUtc, taken: null);
            }

            // 7) Chronic conditions: link the existing ones, create the new ones (owned by this doctor)
            foreach (var conditionId in existingConditionIds)
                prescription.PrescriptionConditions.Add(new PrescriptionCondition { PatientConditionId = conditionId });

            foreach (var name in CleanNames(dto.NewConditionNames))
            {
                prescription.PrescriptionConditions.Add(new PrescriptionCondition
                {
                    PatientCondition = new PatientCondition
                    {
                        PatientConditionId = Guid.NewGuid(),
                        PatientId = visit.PatientId,
                        CreatedByDoctorId = doctorUserId,
                        Name = name
                    }
                });
            }

            // 8) Lab / scan orders + an immediate notification to the patient for each (§8.6)
            foreach (var input in dto.ScanOrders)
                await AddScanOrderAsync(prescription, input, visit.PatientId, doctorUserId, nowUtc);

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();

            return ServiceResult<Guid>.Success(prescription.PrescriptionId);
        }

        // ================= Renew =================

        public async Task<RenewFormDto?> GetRenewFormAsync(string doctorUserId, Guid appointmentId, Guid prescriptionId)
        {
            var nowUtc = DateTimeOffset.UtcNow;
            var (visit, error) = await LoadVisitAsync(doctorUserId, appointmentId, nowUtc);
            if (visit is null || error is not null)
                return null;

            var head = await OwnPrescriptions(doctorUserId, visit, nowUtc)
                .Where(p => p.PrescriptionId == prescriptionId)
                .Select(p => new { p.Status, p.FinishedAtUtc })
                .FirstOrDefaultAsync();
            if (head is null)
                return null;

            var form = await OwnPrescriptions(doctorUserId, visit, nowUtc)
                .Where(p => p.PrescriptionId == prescriptionId)
                .Select(p => new RenewFormDto
                {
                    AppointmentId = visit.AppointmentId,
                    PrescriptionId = p.PrescriptionId,
                    PatientName = visit.PatientName,
                    Diagnosis = p.Diagnosis,
                    TreatmentType = p.TreatmentType,
                    ConditionNames = p.PrescriptionConditions.Select(pc => pc.PatientCondition.Name).ToList(),
                    CreatedOn = p.Appointment.AppointmentDate
                })
                .FirstOrDefaultAsync();
            if (form is null)
                return null;

            form.Medicines = await RenewableMedicines(prescriptionId, head.Status, head.FinishedAtUtc)
                .OrderBy(m => m.MedicineName)
                .Select(m => new RenewMedicineFormDto
                {
                    PrescriptionMedicineId = m.PrescriptionMedicineId,
                    MedicineName = m.MedicineName,
                    Dose = m.Dose,
                    DurationDays = m.DurationDays,
                    Instructions = m.Instructions,
                    Times = m.Times.OrderBy(t => t.TimeOfDay).Select(t => t.TimeOfDay).ToList()
                })
                .ToListAsync();
            return form;
        }

        // Renew updates the same prescription (§8.2): kept medicines restart from today, stopped ones stop,
        // new ones are added; future Pending doses/reminders of the old course become Cancelled
        public async Task<ServiceResult> RenewAsync(string doctorUserId, RenewPrescriptionDto dto)
        {
            // Kept and new medicines must be complete (an existing medicine keeps its name, so it isn't checked)
            var errors = ValidateMedicines(dto.Medicines
                .Where(m => !m.Stop)
                .Select(m => (m.PrescriptionMedicineId is null ? m.MedicineName : "existing", m.Dose, m.DurationDays, m.Instructions, m.Times)));
            if (errors.Count > 0)
                return ServiceResult.Fail(errors);

            var nowUtc = DateTimeOffset.UtcNow;
            var (visit, error) = await LoadVisitAsync(doctorUserId, dto.AppointmentId, nowUtc);
            if (visit is null || error is not null)
                return ServiceResult.Fail(error ?? "Appointment not found.");

            var prescription = await OwnPrescriptions(doctorUserId, visit, nowUtc)
                .FirstOrDefaultAsync(p => p.PrescriptionId == dto.PrescriptionId);
            if (prescription is null)
                return ServiceResult.Fail("Prescription not found.");

            // The medicines the form started from (tracked, so EF adds them to prescription.Medicines)
            var renewable = await RenewableMedicines(prescription.PrescriptionId, prescription.Status, prescription.FinishedAtUtc).ToListAsync();

            // The form must list every one of them exactly once (kept or stopped)
            var sentIds = dto.Medicines.Where(m => m.PrescriptionMedicineId is not null).Select(m => m.PrescriptionMedicineId!.Value).ToList();
            var activeIds = renewable.Select(m => m.PrescriptionMedicineId).ToHashSet();
            if (sentIds.Count != sentIds.Distinct().Count() || !activeIds.SetEquals(sentIds))
                return ServiceResult.Fail("This prescription was just updated. Reload the page and try again.");

            await using var transaction = await _db.Database.BeginTransactionAsync();

            if (!await CompleteVisitAsync(visit, doctorUserId, nowUtc))
                return ServiceResult.Fail("This visit was just updated. Reload the page and try again.");

            // Every existing active medicine: its future Pending doses and reminders end with the old course
            await CancelFutureAsync(activeIds, nowUtc);

            foreach (var item in dto.Medicines)
            {
                if (item.PrescriptionMedicineId is null)
                {
                    if (item.Stop)
                        continue; // Added then removed in the form
                    var added = NewMedicine(item);
                    prescription.Medicines.Add(added);
                    ScheduleCourse(added, item.Times, item.DurationDays, nowUtc, taken: null);
                    continue;
                }

                var medicine = renewable.First(m => m.PrescriptionMedicineId == item.PrescriptionMedicineId);
                if (item.Stop)
                {
                    // Row and old dose logs stay as history (an already stopped one keeps its stop time)
                    if (medicine.Status == PrescriptionMedicineStatus.Active)
                    {
                        medicine.Status = PrescriptionMedicineStatus.Stopped;
                        medicine.StoppedAtUtc = nowUtc;
                    }
                    continue;
                }

                // A medicine of a finished prescription starts again (Spec: on Renew the course restarts)
                medicine.Status = PrescriptionMedicineStatus.Active;
                medicine.StoppedAtUtc = null;

                // Same row: a dose change overwrites the old value (§8.2)
                medicine.Dose = item.Dose.Trim();
                medicine.DurationDays = item.DurationDays;
                medicine.Instructions = item.Instructions.Trim();

                // Times have a composite key: replace them
                await _db.PrescriptionMedicineTimes
                    .Where(t => t.PrescriptionMedicineId == medicine.PrescriptionMedicineId)
                    .ExecuteDeleteAsync();
                foreach (var time in item.Times.Distinct())
                    _db.PrescriptionMedicineTimes.Add(new PrescriptionMedicineTime { PrescriptionMedicineId = medicine.PrescriptionMedicineId, TimeOfDay = time });

                // A dose the patient already marked Taken keeps its slot
                var taken = await _db.MedicationDoseLogs
                    .Where(l => l.PrescriptionMedicineId == medicine.PrescriptionMedicineId
                                && l.Status != DoseLogStatus.Cancelled && l.ScheduledAtUtc > nowUtc)
                    .Select(l => l.ScheduledAtUtc)
                    .ToListAsync();
                ScheduleCourse(medicine, item.Times, item.DurationDays, nowUtc, taken.ToHashSet());
            }

            // Active again from today (a naturally ended prescription can be renewed before it is hidden)
            prescription.Status = PrescriptionStatus.Active;
            prescription.FinishedAtUtc = null;
            prescription.VisibleUntilUtc = null;

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
            return ServiceResult.Success();
        }

        // ================= Finish =================

        // Finish (§8.3): Finished + every medicine Stopped + Pending doses/reminders after now Cancelled; nothing deleted
        public async Task<ServiceResult> FinishAsync(string doctorUserId, Guid appointmentId, Guid prescriptionId)
        {
            var nowUtc = DateTimeOffset.UtcNow;
            var (visit, error) = await LoadVisitAsync(doctorUserId, appointmentId, nowUtc);
            if (visit is null || error is not null)
                return ServiceResult.Fail(error ?? "Appointment not found.");

            var prescription = await OwnPrescriptions(doctorUserId, visit, nowUtc)
                .Include(p => p.Medicines.Where(m => m.Status == PrescriptionMedicineStatus.Active))
                .FirstOrDefaultAsync(p => p.PrescriptionId == prescriptionId);
            if (prescription is null)
                return ServiceResult.Fail("Prescription not found.");
            if (prescription.Status == PrescriptionStatus.Finished)
                return ServiceResult.Fail("This prescription is already finished.");

            await using var transaction = await _db.Database.BeginTransactionAsync();

            if (!await CompleteVisitAsync(visit, doctorUserId, nowUtc))
                return ServiceResult.Fail("This visit was just updated. Reload the page and try again.");

            foreach (var medicine in prescription.Medicines)
            {
                medicine.Status = PrescriptionMedicineStatus.Stopped;
                medicine.StoppedAtUtc = nowUtc;
            }
            await CancelFutureAsync(prescription.Medicines.Select(m => m.PrescriptionMedicineId).ToList(), nowUtc);

            prescription.Status = PrescriptionStatus.Finished;
            prescription.FinishedAtUtc = nowUtc;
            prescription.VisibleUntilUtc = prescription.TreatmentType == TreatmentType.NonChronic
                ? nowUtc.AddDays(HideAfterFinishDays)
                : null; // Chronic is never hidden

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
            return ServiceResult.Success();
        }

        // ================= Scan order (Visit page) =================

        // A lab test / scan on one of this doctor's prescriptions during today's visit.
        // It doesn't complete the visit (only New / Renew / Finish do) and has no status (§8.6)
        public async Task<ServiceResult> AddScanOrderAsync(string doctorUserId, AddScanOrderDto dto)
        {
            var errors = ValidateScanOrders(new[] { dto });
            if (errors.Count > 0)
                return ServiceResult.Fail(errors);

            var nowUtc = DateTimeOffset.UtcNow;
            var (visit, error) = await LoadVisitAsync(doctorUserId, dto.AppointmentId, nowUtc);
            if (visit is null || error is not null)
                return ServiceResult.Fail(error ?? "Appointment not found.");

            var prescription = await OwnPrescriptions(doctorUserId, visit, nowUtc)
                .FirstOrDefaultAsync(p => p.PrescriptionId == dto.PrescriptionId);
            if (prescription is null)
                return ServiceResult.Fail("Prescription not found.");

            await AddScanOrderAsync(prescription, dto, visit.PatientId, doctorUserId, nowUtc);
            await _db.SaveChangesAsync(); // Order + notification in one save
            return ServiceResult.Success();
        }

        // ================= Delete (NonChronic only) =================

        // Only the creating doctor, only NonChronic, with its dependent rows in one transaction (Schema: Prescriptions).
        // Result files the patient uploaded stay with the patient as reports without an order (D-04 #10)
        public async Task<ServiceResult> DeleteAsync(string doctorUserId, Guid prescriptionId)
        {
            var nowUtc = DateTimeOffset.UtcNow;
            var prescription = await _db.Prescriptions
                .Where(p => p.PrescriptionId == prescriptionId
                            && p.Appointment.DoctorId == doctorUserId
                            && (p.VisibleUntilUtc == null || p.VisibleUntilUtc > nowUtc))
                .Select(p => new { p.TreatmentType })
                .FirstOrDefaultAsync();
            if (prescription is null)
                return ServiceResult.Fail("Prescription not found.");
            if (prescription.TreatmentType == TreatmentType.Chronic)
                return ServiceResult.Fail("A chronic prescription can't be deleted.");

            await using var transaction = await _db.Database.BeginTransactionAsync();

            var medicineIds = await _db.PrescriptionMedicines.Where(m => m.PrescriptionId == prescriptionId).Select(m => m.PrescriptionMedicineId).ToListAsync();
            var orderIds = await _db.ScanOrders.Where(o => o.PrescriptionId == prescriptionId).Select(o => o.ScanOrderId).ToListAsync();

            // Children first (the FKs don't cascade)
            await _db.Notifications
                .Where(n => n.PrescriptionId == prescriptionId || (n.ScanOrderId != null && orderIds.Contains(n.ScanOrderId.Value)))
                .ExecuteDeleteAsync();
            await _db.MedicalDocuments
                .Where(d => d.ScanOrderId != null && orderIds.Contains(d.ScanOrderId.Value))
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.ScanOrderId, (Guid?)null));
            await _db.Reminders
                .Where(r => r.PrescriptionMedicineId != null && medicineIds.Contains(r.PrescriptionMedicineId.Value))
                .ExecuteDeleteAsync();
            await _db.MedicationDoseLogs.Where(l => medicineIds.Contains(l.PrescriptionMedicineId)).ExecuteDeleteAsync();
            await _db.PrescriptionMedicineTimes.Where(t => medicineIds.Contains(t.PrescriptionMedicineId)).ExecuteDeleteAsync();
            await _db.PrescriptionMedicines.Where(m => m.PrescriptionId == prescriptionId).ExecuteDeleteAsync();
            await _db.ScanOrders.Where(o => o.PrescriptionId == prescriptionId).ExecuteDeleteAsync();
            await _db.PrescriptionConditions.Where(pc => pc.PrescriptionId == prescriptionId).ExecuteDeleteAsync();
            await _db.Prescriptions.Where(p => p.PrescriptionId == prescriptionId).ExecuteDeleteAsync();

            await transaction.CommitAsync();
            return ServiceResult.Success();
        }

        // ================= Chronic conditions =================

        // Only the doctor who created the condition can rename it (Schema: PatientConditions)
        public async Task<ServiceResult> RenameConditionAsync(string doctorUserId, Guid conditionId, string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return ServiceResult.Fail("Condition name is required.");

            var updated = await _db.PatientConditions
                .Where(c => c.PatientConditionId == conditionId && c.CreatedByDoctorId == doctorUserId)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.Name, name.Trim()));
            return updated == 1 ? ServiceResult.Success() : ServiceResult.Fail("Condition not found.");
        }

        // Only the creator; a condition still linked to a prescription can't be deleted (Schema)
        public async Task<ServiceResult> DeleteConditionAsync(string doctorUserId, Guid conditionId)
        {
            var condition = await _db.PatientConditions
                .Where(c => c.PatientConditionId == conditionId && c.CreatedByDoctorId == doctorUserId)
                .Select(c => new { Linked = c.PrescriptionConditions.Any() })
                .FirstOrDefaultAsync();
            if (condition is null)
                return ServiceResult.Fail("Condition not found.");
            if (condition.Linked)
                return ServiceResult.Fail("This condition is linked to a prescription and can't be deleted.");

            await _db.PatientConditions.Where(c => c.PatientConditionId == conditionId).ExecuteDeleteAsync();
            return ServiceResult.Success();
        }

        // The creating doctor changes his Chronic prescription to NonChronic (Spec §8.4, D-04 #1 as updated 2026-11-30):
        // this prescription's condition links are removed, and the conditions this doctor created are deleted
        // when no other prescription is still linked to them. Other doctors' conditions and links are never touched
        // (only the creating doctor may delete a condition, and their Chronic prescriptions keep their conditions)
        public async Task<ServiceResult> MakeNonChronicAsync(string doctorUserId, Guid prescriptionId)
        {
            var nowUtc = DateTimeOffset.UtcNow;
            var prescription = await _db.Prescriptions
                .Where(p => p.PrescriptionId == prescriptionId && p.Appointment.DoctorId == doctorUserId)
                .Select(p => new
                {
                    p.TreatmentType,
                    p.Status,
                    p.FinishedAtUtc,
                    LinkedConditionIds = p.PrescriptionConditions.Select(pc => pc.PatientConditionId).ToList()
                })
                .FirstOrDefaultAsync();
            if (prescription is null)
                return ServiceResult.Fail("Prescription not found.");
            if (prescription.TreatmentType != TreatmentType.Chronic)
                return ServiceResult.Fail("This prescription is already non-chronic.");

            var linkedIds = prescription.LinkedConditionIds;

            await using var transaction = await _db.Database.BeginTransactionAsync();

            // 1) Only this prescription's links (a NonChronic prescription has no conditions)
            await _db.PrescriptionConditions.Where(pc => pc.PrescriptionId == prescriptionId).ExecuteDeleteAsync();

            // 2) This doctor's own conditions that no other prescription uses any more
            //    (a condition still linked can't be deleted - Schema: PatientConditions)
            await _db.PatientConditions
                .Where(c => linkedIds.Contains(c.PatientConditionId)
                            && c.CreatedByDoctorId == doctorUserId
                            && !c.PrescriptionConditions.Any())
                .ExecuteDeleteAsync();

            // A finished NonChronic prescription is hidden 3 days after its Finish (§8.3)
            DateTimeOffset? visibleUntil = prescription.Status == PrescriptionStatus.Finished && prescription.FinishedAtUtc is DateTimeOffset finished
                ? finished.AddDays(HideAfterFinishDays)
                : null;
            await _db.Prescriptions
                .Where(p => p.PrescriptionId == prescriptionId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(p => p.TreatmentType, TreatmentType.NonChronic)
                    .SetProperty(p => p.VisibleUntilUtc, visibleUntil));

            await transaction.CommitAsync();
            return ServiceResult.Success();
        }

        // ================= Helpers =================

        private sealed record Visit(
            Guid AppointmentId, string PatientId, string PatientName, DateOnly AppointmentDate,
            AppointmentStatus Status, bool ShareMedicalProfile);

        // Today's visit (Cairo) with this doctor: Confirmed, or already Completed by an earlier action today (D-04 #7)
        private async Task<(Visit? Visit, string? Error)> LoadVisitAsync(string doctorUserId, Guid appointmentId, DateTimeOffset nowUtc)
        {
            var a = await _db.Appointments
                .AsNoTracking()
                .Where(x => x.AppointmentId == appointmentId && x.DoctorId == doctorUserId)
                .Select(x => new Visit(x.AppointmentId, x.PatientId, x.Patient.User.FullName, x.AppointmentDate,
                                       x.Status, x.Patient.ShareMedicalProfile))
                .FirstOrDefaultAsync();

            if (a is null)
                return (null, "Appointment not found.");
            if (a.Status != AppointmentStatus.Confirmed && a.Status != AppointmentStatus.Completed)
                return (null, "This appointment is not open for a prescription.");
            if (a.AppointmentDate != DateOnly.FromDateTime(CairoTime.Now(nowUtc)))
                return (null, "You can write a prescription only on the appointment day.");

            return (a, null);
        }

        // First action of the visit: Confirmed -> Completed, and the chat thread on the first completed visit (D-04 #5)
        // Returns false if someone completed it between loading and saving (double submit)
        private async Task<bool> CompleteVisitAsync(Visit visit, string doctorUserId, DateTimeOffset nowUtc)
        {
            if (visit.Status == AppointmentStatus.Completed)
                return true;

            var updated = await _db.Appointments
                .Where(a => a.AppointmentId == visit.AppointmentId && a.Status == AppointmentStatus.Confirmed)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(a => a.Status, AppointmentStatus.Completed)
                    .SetProperty(a => a.CompletedAtUtc, nowUtc));
            if (updated == 0)
                return false;

            var hasThread = await _db.ChatThreads.AnyAsync(t => t.PatientId == visit.PatientId && t.DoctorId == doctorUserId);
            if (!hasThread)
            {
                _db.ChatThreads.Add(new ChatThread
                {
                    ChatThreadId = Guid.NewGuid(),
                    PatientId = visit.PatientId,
                    DoctorId = doctorUserId,
                    CreatedAtUtc = nowUtc
                });
            }
            return true;
        }

        // This doctor's prescriptions for the visit's patient that are not hidden
        private IQueryable<Prescription> OwnPrescriptions(string doctorUserId, Visit visit, DateTimeOffset nowUtc) =>
            _db.Prescriptions.Where(p => p.Appointment.DoctorId == doctorUserId
                                         && p.Appointment.PatientId == visit.PatientId
                                         && (p.VisibleUntilUtc == null || p.VisibleUntilUtc > nowUtc));

        // Conditions the doctor may see and link: his own always; other doctors' only while shared (D-04 #8)
        private IQueryable<PatientCondition> VisibleConditions(string doctorUserId, Visit visit) =>
            _db.PatientConditions.Where(c => c.PatientId == visit.PatientId
                                             && (c.CreatedByDoctorId == doctorUserId || visit.ShareMedicalProfile));

        // The medicines a Renew starts from (fix 5, 2026-11-30):
        //  - Active prescription: its Active medicines (as before)
        //  - Finished prescription (on its own or by Finish): the medicines still running when it ended
        //    (stopped at or after FinishedAtUtc) and those that ran their whole course (no Cancelled dose),
        //    so the doctor doesn't get an empty form. Medicines he stopped earlier in a Renew are not listed.
        //    The doctor can still stop any of them in the form.
        private IQueryable<PrescriptionMedicine> RenewableMedicines(Guid prescriptionId, PrescriptionStatus status, DateTimeOffset? finishedAtUtc)
        {
            var medicines = _db.PrescriptionMedicines.Where(m => m.PrescriptionId == prescriptionId);
            if (status != PrescriptionStatus.Finished || finishedAtUtc is not DateTimeOffset end)
                return medicines.Where(m => m.Status == PrescriptionMedicineStatus.Active);

            return medicines.Where(m => m.Status == PrescriptionMedicineStatus.Active
                                        || (m.StoppedAtUtc != null && m.StoppedAtUtc >= end)
                                        || !m.DoseLogs.Any(l => l.Status == DoseLogStatus.Cancelled));
        }

        // Pending doses and medication reminders after now -> Cancelled (rows are kept)
        private async Task CancelFutureAsync(ICollection<Guid> medicineIds, DateTimeOffset nowUtc)
        {
            if (medicineIds.Count == 0)
                return;

            await _db.MedicationDoseLogs
                .Where(l => medicineIds.Contains(l.PrescriptionMedicineId)
                            && l.Status == DoseLogStatus.Pending && l.ScheduledAtUtc > nowUtc)
                .ExecuteUpdateAsync(s => s.SetProperty(l => l.Status, DoseLogStatus.Cancelled));

            await _db.Reminders
                .Where(r => r.PrescriptionMedicineId != null && medicineIds.Contains(r.PrescriptionMedicineId.Value)
                            && r.Status == ReminderStatus.Pending && r.DueAtUtc > nowUtc)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, ReminderStatus.Cancelled));
        }

        private async Task AddScanOrderAsync(Prescription prescription, ScanOrderInputDto input,
                                             string patientId, string doctorUserId, DateTimeOffset nowUtc)
        {
            var order = new ScanOrder
            {
                ScanOrderId = Guid.NewGuid(),
                ScanType = input.ScanType,
                ScanName = input.ScanName.Trim(),
                Notes = string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes.Trim(),
                CreatedAtUtc = nowUtc
            };
            prescription.ScanOrders.Add(order);

            var doctorName = await _db.Users.Where(u => u.Id == doctorUserId).Select(u => u.FullName).FirstAsync();
            // Saved with the order in the caller's SaveChanges (one transaction)
            await _notifications.CreateAsync(new CreateNotificationDto
            {
                UserId = patientId,
                EventType = NotificationEventType.ScanOrderCreated,
                Title = "New lab or scan request",
                Body = $"Dr. {doctorName} requested: {order.ScanName}. You can upload the result from your medical profile.",
                ScanOrderId = order.ScanOrderId
            }, saveChanges: false);
        }

        private static List<string> ValidateScanOrders(IEnumerable<ScanOrderInputDto> orders)
        {
            var list = orders.ToList();
            var errors = new List<string>();
            if (list.Any(o => !Enum.IsDefined(o.ScanType) || string.IsNullOrWhiteSpace(o.ScanName)))
                errors.Add("Each scan order needs a type and a name.");
            return errors;
        }

        private static PrescriptionMedicine NewMedicine(IMedicineInput item)
        {
            var medicine = new PrescriptionMedicine
            {
                PrescriptionMedicineId = Guid.NewGuid(),
                MedicineName = item.MedicineName.Trim(),
                Dose = item.Dose.Trim(),
                DurationDays = item.DurationDays,
                Instructions = item.Instructions.Trim(),
                Status = PrescriptionMedicineStatus.Active
            };
            foreach (var time in item.Times.Distinct())
                medicine.Times.Add(new PrescriptionMedicineTime { TimeOfDay = time });
            return medicine;
        }

        // Dose logs + reminders for a course that starts today (D-04 #3): only times later than now,
        // for DurationDays days counted from today's Cairo date
        private static void ScheduleCourse(PrescriptionMedicine medicine, IEnumerable<TimeOnly> dailyTimes, int durationDays,
                                           DateTimeOffset nowUtc, HashSet<DateTimeOffset>? taken)
        {
            var times = dailyTimes.Distinct().OrderBy(t => t).ToList();
            var startDate = DateOnly.FromDateTime(CairoTime.Now(nowUtc));
            var scheduled = taken ?? new HashSet<DateTimeOffset>(); // Also skips a duplicate instant on a summer-time change

            for (var day = 0; day < durationDays; day++)
            {
                foreach (var time in times)
                {
                    var dueUtc = CairoTime.ToUtc(startDate.AddDays(day), time);
                    if (dueUtc <= nowUtc || !scheduled.Add(dueUtc))
                        continue;

                    medicine.DoseLogs.Add(new MedicationDoseLog
                    {
                        MedicationDoseLogId = Guid.NewGuid(),
                        ScheduledAtUtc = dueUtc,
                        Status = DoseLogStatus.Pending
                    });
                    medicine.Reminders.Add(new Reminder
                    {
                        ReminderId = Guid.NewGuid(),
                        DueAtUtc = dueUtc,
                        Status = ReminderStatus.Pending
                    });
                }
            }
        }

        private static List<string> ValidateNew(CreatePrescriptionDto dto)
        {
            var errors = new List<string>();

            if (string.IsNullOrWhiteSpace(dto.Diagnosis))
                errors.Add("Diagnosis is required.");
            if (string.IsNullOrWhiteSpace(dto.Complaint))
                errors.Add("Complaint is required.");
            if (!Enum.IsDefined(dto.TreatmentType))
                errors.Add("Choose the treatment type.");

            // Conditions belong to Chronic prescriptions only, and a Chronic one needs at least one (Spec §8.4)
            var hasConditions = dto.ExistingConditionIds.Count > 0 || CleanNames(dto.NewConditionNames).Count > 0;
            if (dto.TreatmentType == TreatmentType.NonChronic && hasConditions)
                errors.Add("Only a chronic prescription can have chronic conditions.");
            if (dto.TreatmentType == TreatmentType.Chronic && !hasConditions)
                errors.Add("Choose or add the chronic condition.");

            errors.AddRange(ValidateMedicines(dto.Medicines.Select(m => (m.MedicineName, m.Dose, m.DurationDays, m.Instructions, m.Times))));
            errors.AddRange(ValidateScanOrders(dto.ScanOrders));
            return errors;
        }

        // Zero medicines is allowed (D-04 #6), but each medicine must be complete
        private static List<string> ValidateMedicines(IEnumerable<(string Name, string Dose, int DurationDays, string Instructions, List<TimeOnly> Times)> medicines)
        {
            var list = medicines.ToList();
            var errors = new List<string>();

            if (list.Any(m => string.IsNullOrWhiteSpace(m.Name) || string.IsNullOrWhiteSpace(m.Dose) || string.IsNullOrWhiteSpace(m.Instructions)))
                errors.Add("Each medicine needs a name, a dose and instructions.");
            if (list.Any(m => m.DurationDays <= 0))
                errors.Add("Each medicine needs a duration of at least one day.");
            if (list.Any(m => m.Times.Count == 0))
                errors.Add("Each medicine needs at least one daily time.");
            if (list.Any(m => m.Times.Distinct().Count() != m.Times.Count))
                errors.Add("A medicine has the same time twice.");

            return errors;
        }

        // Trimmed, non-empty, without duplicates (ignoring case)
        private static List<string> CleanNames(IEnumerable<string> names) =>
            names.Where(n => !string.IsNullOrWhiteSpace(n))
                 .Select(n => n.Trim())
                 .Distinct(StringComparer.OrdinalIgnoreCase)
                 .ToList();
    }
}
