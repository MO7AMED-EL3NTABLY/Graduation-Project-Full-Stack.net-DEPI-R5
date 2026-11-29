using Microsoft.EntityFrameworkCore;
using MVC.BLL.Common;
using MVC.BLL.DTOs.Prescriptions;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Entities.Prescriptions;
using MVC.DAL.Enums;

namespace MVC.BLL.Services.Prescriptions
{
    // Patient - Medical profile (Figma P09, Design Doc §8.6-8.7): sharing switch, conditions,
    // documents and scan order results. Files are stored with a StorageKey, never a public link
    public class MedicalProfileService : IMedicalProfileService
    {
        private const string Folder = "medical-documents";

        private readonly MediCareDbContext _db;
        private readonly IFileStorage _files;

        public MedicalProfileService(MediCareDbContext db, IFileStorage files)
        {
            _db = db;
            _files = files;
        }

        public async Task<MedicalProfileDto?> GetAsync(string patientId)
        {
            var nowUtc = DateTimeOffset.UtcNow;
            var patient = await _db.PatientProfiles
                .Where(p => p.PatientId == patientId)
                .Select(p => new { p.ShareMedicalProfile, p.DateOfBirth, p.Gender })
                .FirstOrDefaultAsync();
            if (patient is null)
                return null;

            var conditions = await _db.PatientConditions
                .Where(c => c.PatientId == patientId)
                .Select(c => new { c.Name, Doctor = c.CreatedByDoctor.User.FullName, Linked = c.PrescriptionConditions.Count })
                .ToListAsync();

            var documents = await VisibleDocuments(patientId, nowUtc)
                .OrderByDescending(d => d.UploadedAtUtc)
                .Select(d => new ProfileDocumentDto
                {
                    MedicalDocumentId = d.MedicalDocumentId,
                    FileName = d.OriginalFileName,
                    ContentType = d.ContentType,
                    FileSizeBytes = d.FileSizeBytes,
                    UploadedAtUtc = d.UploadedAtUtc,
                    ScanName = d.ScanOrder != null ? d.ScanOrder.ScanName : null
                })
                .ToListAsync();

            var scanOrders = await VisibleScanOrders(patientId, nowUtc)
                .OrderByDescending(s => s.CreatedAtUtc)
                .Select(s => new OpenScanOrderDto
                {
                    ScanOrderId = s.ScanOrderId,
                    ScanName = s.ScanName,
                    ScanType = s.ScanType,
                    DoctorName = s.Prescription.Appointment.Doctor.User.FullName,
                    CreatedAtUtc = s.CreatedAtUtc,
                    ResultCount = s.MedicalDocuments.Count
                })
                .ToListAsync();

            var today = DateOnly.FromDateTime(CairoTime.Now(nowUtc));
            var age = today.Year - patient.DateOfBirth.Year;
            if (patient.DateOfBirth > today.AddYears(-age))
                age--;

            return new MedicalProfileDto
            {
                ShareMedicalProfile = patient.ShareMedicalProfile,
                DateOfBirth = patient.DateOfBirth,
                Age = Math.Max(age, 0),
                Gender = patient.Gender,
                Conditions = conditions
                    .GroupBy(c => c.Name.Trim(), StringComparer.OrdinalIgnoreCase)
                    .Select(g => new ProfileConditionDto
                    {
                        Name = g.First().Name.Trim(),
                        DoctorNames = g.Select(c => c.Doctor).Distinct().ToList(),
                        LinkedPrescriptions = g.Sum(c => c.Linked)
                    })
                    .OrderBy(c => c.Name)
                    .ToList(),
                Documents = documents,
                ScanOrders = scanOrders
            };
        }

        // Sharing on/off - turning it off removes doctors' access at once (they keep nothing)
        public async Task<ServiceResult> SetSharingAsync(string patientId, bool share)
        {
            var updated = await _db.PatientProfiles
                .Where(p => p.PatientId == patientId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.ShareMedicalProfile, share));
            return updated == 1 ? ServiceResult.Success() : ServiceResult.Fail("Account not found.");
        }

        // An old report (no order) or a result for one of the patient's own scan orders.
        // The patient comes from the login, never from the form; the order's patient is checked
        // through ScanOrder -> Prescription -> Appointment -> PatientId (Schema: MedicalDocuments)
        public async Task<ServiceResult> UploadAsync(string patientId, FileUpload? file, Guid? scanOrderId)
        {
            var error = FileRules.ValidateDocument(file);
            if (error is not null)
                return ServiceResult.Fail(error);

            if (scanOrderId is Guid orderId
                && !await VisibleScanOrders(patientId, DateTimeOffset.UtcNow).AnyAsync(s => s.ScanOrderId == orderId))
                return ServiceResult.Fail("Scan order not found.");

            var key = await _files.SaveAsync(file!, Folder);
            try
            {
                _db.MedicalDocuments.Add(new MedicalDocument
                {
                    MedicalDocumentId = Guid.NewGuid(),
                    PatientId = patientId,
                    ScanOrderId = scanOrderId,
                    StorageKey = key,
                    OriginalFileName = Path.GetFileName(file!.FileName),
                    ContentType = FileRules.ContentTypeFor(file.FileName),
                    FileSizeBytes = file.Length,
                    UploadedAtUtc = DateTimeOffset.UtcNow
                });
                await _db.SaveChangesAsync();
            }
            catch
            {
                _files.Delete(key); // No orphan file if the row wasn't saved
                throw;
            }
            return ServiceResult.Success();
        }

        // Permanent delete of the patient's own document; conditions are not affected (Spec §8.7)
        public async Task<ServiceResult> DeleteAsync(string patientId, Guid documentId)
        {
            var document = await _db.MedicalDocuments
                .FirstOrDefaultAsync(d => d.MedicalDocumentId == documentId && d.PatientId == patientId);
            if (document is null)
                return ServiceResult.Fail("Document not found.");

            _db.MedicalDocuments.Remove(document);
            await _db.SaveChangesAsync();
            _files.Delete(document.StorageKey); // After the row is gone
            return ServiceResult.Success();
        }

        // Documents the patient sees: all his own, except results of hidden prescriptions (§8.3)
        private IQueryable<MedicalDocument> VisibleDocuments(string patientId, DateTimeOffset nowUtc) =>
            _db.MedicalDocuments.Where(d => d.PatientId == patientId
                && (d.ScanOrderId == null
                    || d.ScanOrder!.Prescription.VisibleUntilUtc == null
                    || d.ScanOrder.Prescription.VisibleUntilUtc > nowUtc));

        // The patient's scan orders on prescriptions that are still shown
        private IQueryable<ScanOrder> VisibleScanOrders(string patientId, DateTimeOffset nowUtc) =>
            _db.ScanOrders.Where(s => s.Prescription.Appointment.PatientId == patientId
                && (s.Prescription.VisibleUntilUtc == null || s.Prescription.VisibleUntilUtc > nowUtc));
    }
}
