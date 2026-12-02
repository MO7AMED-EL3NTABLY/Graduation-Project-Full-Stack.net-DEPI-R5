using Microsoft.EntityFrameworkCore;
using MVC.BLL.DTOs.Prescriptions;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Enums;

namespace MVC.BLL.Services.Prescriptions
{
    // Patient - Prescriptions page (Figma P07): the patient's own prescriptions from every doctor, read only.
    // Hidden NonChronic prescriptions (VisibleUntilUtc passed) and their scan orders are not shown (§8.3)
    public class PatientPrescriptionService : IPatientPrescriptionService
    {
        private readonly MediCareDbContext _db;

        public PatientPrescriptionService(MediCareDbContext db) => _db = db;

        public async Task<PatientPrescriptionsPageDto> GetPageAsync(string patientId, Guid? selectedId)
        {
            var nowUtc = DateTimeOffset.UtcNow;

            var rows = await _db.Prescriptions
                .Where(p => p.Appointment.PatientId == patientId
                            && (p.VisibleUntilUtc == null || p.VisibleUntilUtc > nowUtc))
                .OrderByDescending(p => p.Appointment.AppointmentDate)
                .Select(p => new PatientPrescriptionRowDto
                {
                    PrescriptionId = p.PrescriptionId,
                    Diagnosis = p.Diagnosis,
                    DoctorName = p.Appointment.Doctor.User.FullName,
                    TreatmentType = p.TreatmentType,
                    Status = p.Status,
                    LastDoseAtUtc = p.Medicines
                        .Where(m => m.Status == PrescriptionMedicineStatus.Active)
                        .SelectMany(m => m.DoseLogs)
                        .Where(l => l.Status != DoseLogStatus.Cancelled)
                        .Max(l => (DateTimeOffset?)l.ScheduledAtUtc),
                    FinishedAtUtc = p.FinishedAtUtc,
                    VisibleUntilUtc = p.VisibleUntilUtc
                })
                .ToListAsync();

            var page = new PatientPrescriptionsPageDto
            {
                Active = rows.Where(r => r.Status == PrescriptionStatus.Active).ToList(),
                Finished = rows.Where(r => r.Status == PrescriptionStatus.Finished).ToList()
            };

            // The selected one must be in the visible list (ownership + not hidden); default: the first active
            var id = selectedId is Guid wanted && rows.Any(r => r.PrescriptionId == wanted)
                ? wanted
                : (page.Active.FirstOrDefault() ?? page.Finished.FirstOrDefault())?.PrescriptionId;
            if (id is not null)
                page.Selected = await GetDetailsAsync(id.Value);

            return page;
        }

        public Task<string?> GetMedicineNameForAIAsync(
    string patientId,
    Guid prescriptionMedicineId)
        {
            var nowUtc = DateTimeOffset.UtcNow;

            return _db.PrescriptionMedicines
                .Where(m => m.PrescriptionMedicineId == prescriptionMedicineId
                            && m.Prescription.Appointment.PatientId == patientId
                            && (m.Prescription.VisibleUntilUtc == null
                                || m.Prescription.VisibleUntilUtc > nowUtc))
                .Select(m => m.MedicineName)
                .FirstOrDefaultAsync();
        }

        private Task<PatientPrescriptionDto?> GetDetailsAsync(Guid prescriptionId) =>
            _db.Prescriptions
                .Where(p => p.PrescriptionId == prescriptionId)
                .Select(p => new PatientPrescriptionDto
                {
                    PrescriptionId = p.PrescriptionId,
                    Diagnosis = p.Diagnosis,
                    Complaint = p.Complaint,
                    TreatmentNotes = p.TreatmentNotes,
                    DoctorName = p.Appointment.Doctor.User.FullName,
                    SpecialtyEn = p.Appointment.Doctor.Specialty.NameEn,
                    SpecialtyAr = p.Appointment.Doctor.Specialty.NameAr,
                    CreatedOn = p.Appointment.AppointmentDate,
                    TreatmentType = p.TreatmentType,
                    Status = p.Status,
                    VisibleUntilUtc = p.VisibleUntilUtc,
                    Medicines = p.Medicines
                        .OrderBy(m => m.Status)
                        .ThenBy(m => m.MedicineName)
                        .Select(m => new PatientMedicineDto
                        {
                            PrescriptionMedicineId = m.PrescriptionMedicineId,
                            MedicineName = m.MedicineName,
                            Dose = m.Dose,
                            Instructions = m.Instructions,
                            DurationDays = m.DurationDays,
                            Times = m.Times.OrderBy(t => t.TimeOfDay).Select(t => t.TimeOfDay).ToList(),
                            Status = m.Status
                        })
                        .ToList(),
                    ScanOrders = p.ScanOrders
                        .OrderByDescending(s => s.CreatedAtUtc)
                        .Select(s => new PatientScanOrderDto
                        {
                            ScanOrderId = s.ScanOrderId,
                            ScanType = s.ScanType,
                            ScanName = s.ScanName,
                            Notes = s.Notes,
                            CreatedAtUtc = s.CreatedAtUtc,
                            Results = s.MedicalDocuments
                                .OrderBy(d => d.UploadedAtUtc)
                                .Select(d => new PatientFileDto
                                {
                                    MedicalDocumentId = d.MedicalDocumentId,
                                    FileName = d.OriginalFileName,
                                    FileSizeBytes = d.FileSizeBytes
                                })
                                .ToList()
                        })
                        .ToList()
                })
                .FirstOrDefaultAsync();
    }
}
