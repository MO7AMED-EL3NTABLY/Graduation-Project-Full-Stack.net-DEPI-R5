using MVC.BLL.Common;
using MVC.BLL.DTOs.Prescriptions;

namespace MVC.BLL.Interfaces
{
    // Module 4 - prescriptions created and managed by the doctor during a visit
    public interface IPrescriptionService
    {
        // Data for the New Prescription page - null if the visit isn't open today
        Task<PrescriptionFormDto?> GetCreateFormAsync(string doctorUserId, Guid appointmentId);

        // New Prescription during a visit - completes the appointment
        // Returns the new PrescriptionId on success
        Task<ServiceResult<Guid>> CreateAsync(string doctorUserId, CreatePrescriptionDto dto);

        // Data for the Renew page - null if the visit isn't open today or the prescription isn't this doctor's
        Task<RenewFormDto?> GetRenewFormAsync(string doctorUserId, Guid appointmentId, Guid prescriptionId);

        // Renew during today's visit - completes the appointment if it is the first action
        Task<ServiceResult> RenewAsync(string doctorUserId, RenewPrescriptionDto dto);

        // Finish during today's visit - completes the appointment if it is the first action
        Task<ServiceResult> FinishAsync(string doctorUserId, Guid appointmentId, Guid prescriptionId);

        // Lab test / scan on one of the doctor's prescriptions during today's visit - notifies the patient
        Task<ServiceResult> AddScanOrderAsync(string doctorUserId, AddScanOrderDto dto);

        // Physically delete one of the doctor's NonChronic prescriptions with its dependent rows
        Task<ServiceResult> DeleteAsync(string doctorUserId, Guid prescriptionId);

        // Chronic conditions - only the doctor who created the condition
        Task<ServiceResult> RenameConditionAsync(string doctorUserId, Guid conditionId, string name);
        Task<ServiceResult> DeleteConditionAsync(string doctorUserId, Guid conditionId);

        // The creating doctor changes his Chronic prescription to NonChronic + condition cleanup (D-04 #1)
        Task<ServiceResult> MakeNonChronicAsync(string doctorUserId, Guid prescriptionId);
    }

    // Module 4 - the doctor's Visit page: appointment + the patient's record he may see
    public interface IVisitService
    {
        // Null if this isn't the doctor's Confirmed or Completed appointment
        Task<VisitDto?> GetAsync(string doctorUserId, Guid appointmentId);

        // One prescription: the doctor's own, or another doctor's (view only) while shared - null otherwise
        Task<DoctorPrescriptionDto?> GetPrescriptionAsync(string doctorUserId, Guid prescriptionId);
    }

    // Module 4 - the patient's Prescriptions page (read only)
    public interface IPatientPrescriptionService
    {
        // The patient's visible prescriptions + the selected one (or the first active)
        Task<PatientPrescriptionsPageDto> GetPageAsync(
            string patientId,
            Guid? selectedId);

        // Get medicine name only if it belongs to the patient's own visible prescription
        Task<string?> GetMedicineNameForAIAsync(
            string patientId,
            Guid prescriptionMedicineId);
    }

    // Module 4 - the patient's Medications page: dose schedule + Taken
    public interface IMedicationService
    {
        // One day's doses (default: today in Cairo) + the week strip
        Task<MedicationDayDto> GetDayAsync(string patientId, DateOnly? date);

        // The patient taps Taken on one of their own Pending doses
        Task<ServiceResult> MarkTakenAsync(string patientId, Guid doseLogId);
    }

    // Module 4 - the patient's Medical profile: sharing, conditions, documents and scan results
    public interface IMedicalProfileService
    {
        Task<MedicalProfileDto?> GetAsync(string patientId);
        Task<ServiceResult> SetSharingAsync(string patientId, bool share);

        // scanOrderId = null for an old report without an order
        Task<ServiceResult> UploadAsync(string patientId, FileUpload? file, Guid? scanOrderId);
        Task<ServiceResult> DeleteAsync(string patientId, Guid documentId);
    }

    // Module 4 - opening a medical document: the patient, or an authorized doctor (D-04 #8)
    public interface IMedicalFileAccessService
    {
        Task<StoredFile?> GetAsync(string requesterId, bool requesterIsDoctor, Guid documentId);
    }

    // Module 4 - background rules (medicine end, natural prescription end, PrescriptionExpiring)
    public interface IPrescriptionLifecycleService
    {
        Task RunAsync(CancellationToken cancellationToken);
    }
}
