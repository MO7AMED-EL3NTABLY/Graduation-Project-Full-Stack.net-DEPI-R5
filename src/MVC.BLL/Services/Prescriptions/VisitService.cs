using Microsoft.EntityFrameworkCore;
using MVC.BLL.Common;
using MVC.BLL.DTOs.Prescriptions;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Enums;

namespace MVC.BLL.Services.Prescriptions
{
    // Doctor - Visit page (Figma D03): the appointment and the patient's record
    // What the doctor sees follows Design Doc §8.7 and Decision Log D-04 #8:
    // his own prescriptions/conditions always; other doctors' only while the patient shares the profile (view only);
    // hidden NonChronic prescriptions (with their scan orders and results) and dose logs never
    public class VisitService : IVisitService
    {
        private readonly MediCareDbContext _db;

        public VisitService(MediCareDbContext db) => _db = db;

        public async Task<VisitDto?> GetAsync(string doctorUserId, Guid appointmentId)
        {
            var nowUtc = DateTimeOffset.UtcNow;
            var today = DateOnly.FromDateTime(CairoTime.Now(nowUtc));

            // The record is open only through this doctor's Confirmed or Completed appointment
            var visit = await _db.Appointments
                .AsNoTracking()
                .Where(a => a.AppointmentId == appointmentId
                            && a.DoctorId == doctorUserId
                            && (a.Status == AppointmentStatus.Confirmed || a.Status == AppointmentStatus.Completed))
                .Select(a => new
                {
                    a.AppointmentId,
                    a.PatientId,
                    a.Status,
                    a.AppointmentDate,
                    ShiftStart = a.Shift != null ? a.Shift.StartTime : a.AdditionalShift!.StartTime,
                    ShiftEnd = a.Shift != null ? a.Shift.EndTime : a.AdditionalShift!.EndTime,
                    a.BookedAtUtc,
                    a.VisitFee,
                    PatientName = a.Patient.User.FullName,
                    a.Patient.User.PhoneNumber,
                    a.Patient.DateOfBirth,
                    a.Patient.Gender,
                    a.Patient.ShareMedicalProfile
                })
                .FirstOrDefaultAsync();

            if (visit is null)
                return null;

            var patientId = visit.PatientId;
            var shared = visit.ShareMedicalProfile;

            var conditions = await _db.PatientConditions
                .Where(c => c.PatientId == patientId && (c.CreatedByDoctorId == doctorUserId || shared))
                .OrderBy(c => c.Name)
                .Select(c => new VisitConditionDto
                {
                    PatientConditionId = c.PatientConditionId,
                    Name = c.Name,
                    CreatedByDoctorName = c.CreatedByDoctor.User.FullName,
                    IsMine = c.CreatedByDoctorId == doctorUserId
                })
                .ToListAsync();

            var prescriptions = await _db.Prescriptions
                .Where(p => p.Appointment.PatientId == patientId
                            && (p.VisibleUntilUtc == null || p.VisibleUntilUtc > nowUtc) // Not hidden (§8.3)
                            && (p.Appointment.DoctorId == doctorUserId || shared))
                .OrderByDescending(p => p.Status == PrescriptionStatus.Active)
                .ThenByDescending(p => p.Appointment.AppointmentDate)
                .Select(p => new VisitPrescriptionDto
                {
                    PrescriptionId = p.PrescriptionId,
                    Diagnosis = p.Diagnosis,
                    DoctorName = p.Appointment.Doctor.User.FullName,
                    IsMine = p.Appointment.DoctorId == doctorUserId,
                    TreatmentType = p.TreatmentType,
                    Status = p.Status,
                    MedicineCount = p.Medicines.Count,
                    ScanOrderCount = p.ScanOrders.Count,
                    CreatedOn = p.Appointment.AppointmentDate
                })
                .ToListAsync();

            // Reports without an order: only while shared. Scan results: like their prescription (own, or shared) and never when hidden
            var documents = await _db.MedicalDocuments
                .Where(d => d.PatientId == patientId
                            && ((d.ScanOrderId == null && shared)
                                || (d.ScanOrderId != null
                                    && (d.ScanOrder!.Prescription.VisibleUntilUtc == null || d.ScanOrder.Prescription.VisibleUntilUtc > nowUtc)
                                    && (d.ScanOrder.Prescription.Appointment.DoctorId == doctorUserId || shared))))
                .OrderByDescending(d => d.UploadedAtUtc)
                .Select(d => new VisitDocumentDto
                {
                    MedicalDocumentId = d.MedicalDocumentId,
                    FileName = d.OriginalFileName,
                    ScanName = d.ScanOrder != null ? d.ScanOrder.ScanName : null,
                    UploadedAtUtc = d.UploadedAtUtc
                })
                .ToListAsync();

            var previousVisits = await _db.Appointments
                .Where(a => a.PatientId == patientId && a.DoctorId == doctorUserId
                            && a.Status == AppointmentStatus.Completed && a.AppointmentId != visit.AppointmentId)
                .OrderByDescending(a => a.AppointmentDate)
                .Select(a => a.AppointmentDate)
                .Take(5)
                .ToListAsync();

            return new VisitDto
            {
                AppointmentId = visit.AppointmentId,
                Status = visit.Status,
                AppointmentDate = visit.AppointmentDate,
                ShiftStart = visit.ShiftStart,
                ShiftEnd = visit.ShiftEnd,
                BookedAtUtc = visit.BookedAtUtc,
                VisitFee = visit.VisitFee,
                CanPrescribe = visit.AppointmentDate == today, // Confirmed or Completed today: New / Renew / Finish are allowed (D-04 #7)
                PatientName = visit.PatientName,
                Age = AgeOn(visit.DateOfBirth, today),
                Gender = visit.Gender,
                MaskedPhone = Mask(visit.PhoneNumber),
                ShareMedicalProfile = shared,
                Conditions = conditions,
                Prescriptions = prescriptions,
                Documents = documents,
                PreviousVisits = previousVisits
            };
        }

        // One prescription for the doctor: his own, or another doctor's while the patient shares the profile
        // and the doctor has a Confirmed or Completed appointment with the patient. Hidden ones never (D-04 #8)
        public async Task<DoctorPrescriptionDto?> GetPrescriptionAsync(string doctorUserId, Guid prescriptionId)
        {
            var nowUtc = DateTimeOffset.UtcNow;
            return await _db.Prescriptions
                .Where(p => p.PrescriptionId == prescriptionId
                            && (p.VisibleUntilUtc == null || p.VisibleUntilUtc > nowUtc)
                            && (p.Appointment.DoctorId == doctorUserId
                                || (p.Appointment.Patient.ShareMedicalProfile
                                    && _db.Appointments.Any(a => a.PatientId == p.Appointment.PatientId
                                                                 && a.DoctorId == doctorUserId
                                                                 && (a.Status == AppointmentStatus.Confirmed || a.Status == AppointmentStatus.Completed)))))
                .Select(p => new DoctorPrescriptionDto
                {
                    PrescriptionId = p.PrescriptionId,
                    PatientName = p.Appointment.Patient.User.FullName,
                    IsMine = p.Appointment.DoctorId == doctorUserId,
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
                    ConditionNames = p.PrescriptionConditions.Select(pc => pc.PatientCondition.Name).ToList(),
                    Medicines = p.Medicines
                        .OrderBy(m => m.Status)
                        .ThenBy(m => m.MedicineName)
                        .Select(m => new PatientMedicineDto
                        {
                            MedicineName = m.MedicineName,
                            Dose = m.Dose,
                            Instructions = m.Instructions,
                            DurationDays = m.DurationDays,
                            Times = m.Times.OrderBy(t => t.TimeOfDay).Select(t => t.TimeOfDay).ToList(),
                            Status = m.Status
                        })
                        .ToList(),
                    ScanOrders = p.ScanOrders
                        .OrderByDescending(o => o.CreatedAtUtc)
                        .Select(o => new PatientScanOrderDto
                        {
                            ScanOrderId = o.ScanOrderId,
                            ScanType = o.ScanType,
                            ScanName = o.ScanName,
                            Notes = o.Notes,
                            CreatedAtUtc = o.CreatedAtUtc,
                            Results = o.MedicalDocuments
                                .OrderBy(d => d.UploadedAtUtc)
                                .Select(d => new PatientFileDto { MedicalDocumentId = d.MedicalDocumentId, FileName = d.OriginalFileName, FileSizeBytes = d.FileSizeBytes })
                                .ToList()
                        })
                        .ToList()
                })
                .FirstOrDefaultAsync();
        }

        private static int AgeOn(DateOnly birth, DateOnly today)
        {
            var age = today.Year - birth.Year;
            if (birth > today.AddYears(-age))
                age--;
            return Math.Max(age, 0);
        }

        // +201001234567 -> +20100 •••• 567
        private static string? Mask(string? phone) =>
            string.IsNullOrEmpty(phone) || phone.Length < 9
                ? phone
                : phone[..6] + " •••• " + phone[^3..];
    }
}
