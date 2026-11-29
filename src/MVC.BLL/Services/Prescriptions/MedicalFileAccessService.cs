using Microsoft.EntityFrameworkCore;
using MVC.BLL.Common;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Enums;

namespace MVC.BLL.Services.Prescriptions
{
    // Who can open a medical document (Design Doc §8.7, Decision Log D-04 #8). Every download comes through here
    public class MedicalFileAccessService : IMedicalFileAccessService
    {
        private readonly MediCareDbContext _db;
        private readonly IFileStorage _files;

        public MedicalFileAccessService(MediCareDbContext db, IFileStorage files)
        {
            _db = db;
            _files = files;
        }

        public async Task<StoredFile?> GetAsync(string requesterId, bool requesterIsDoctor, Guid documentId)
        {
            var nowUtc = DateTimeOffset.UtcNow;
            var d = await _db.MedicalDocuments
                .Where(x => x.MedicalDocumentId == documentId)
                .Select(x => new
                {
                    x.PatientId,
                    x.StorageKey,
                    x.OriginalFileName,
                    x.Patient.ShareMedicalProfile,
                    HasOrder = x.ScanOrderId != null,
                    Hidden = x.ScanOrder != null && x.ScanOrder.Prescription.VisibleUntilUtc != null
                             && x.ScanOrder.Prescription.VisibleUntilUtc <= nowUtc,
                    OrderDoctorId = x.ScanOrder != null ? x.ScanOrder.Prescription.Appointment.DoctorId : null
                })
                .FirstOrDefaultAsync();

            if (d is null || d.Hidden)
                return null;

            var allowed = d.PatientId == requesterId; // The owner
            if (!allowed && requesterIsDoctor)
            {
                // A doctor needs a Confirmed or Completed appointment with the patient, and either
                // sharing on, or the result of his own scan order
                var hasVisit = await _db.Appointments.AnyAsync(a => a.PatientId == d.PatientId && a.DoctorId == requesterId
                    && (a.Status == AppointmentStatus.Confirmed || a.Status == AppointmentStatus.Completed));
                allowed = hasVisit && (d.ShareMedicalProfile || (d.HasOrder && d.OrderDoctorId == requesterId));
            }
            if (!allowed)
                return null;

            var stream = _files.OpenRead(d.StorageKey);
            return stream is null ? null : new StoredFile(stream, FileRules.ContentTypeFor(d.StorageKey), d.OriginalFileName);
        }
    }
}
