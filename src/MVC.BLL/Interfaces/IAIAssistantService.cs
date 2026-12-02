using MVC.BLL.Common;
using MVC.BLL.DTOs.AI;

namespace MVC.BLL.Interfaces
{
    // Module 8 - Ask AI on Medicine + AI Report Explanation (one shared temporary chat, Design Doc §11.1-11.3)
    public interface IAIAssistantService
    {
        // The patient's active medicines and PDF reports for the side lists.
        // Returns null when a given start id doesn't belong to this patient (IDOR)
        Task<AIAssistantPageDto?> GetPageAsync(
            string patientId,
            Guid? prescriptionMedicineId,
            Guid? medicalDocumentId,
            CancellationToken cancellationToken = default);

        // Upload a new PDF report from the AI page. It is saved as a normal MedicalDocument in the
        // patient's medical profile (same rules as the Medical profile page); the explanation is never saved
        Task<ServiceResult<AIReportItemDto>> UploadReportAsync(
            string patientId,
            FileUpload? file,
            CancellationToken cancellationToken = default);

        // uiLanguage = "ar" or "en" - used when the language of the message is unclear
        Task<ServiceResult<AIChatReplyDto>> SendAsync(
            string patientId,
            AIChatRequestDto request,
            string uiLanguage,
            CancellationToken cancellationToken = default);
    }

    // Module 8 - Emergency Assistant (separate temporary chat, Design Doc §11.4)
    public interface IEmergencyAIService
    {
        Task<ServiceResult<EmergencyReplyDto>> SendAsync(
            string patientId,
            EmergencyChatRequestDto request,
            string uiLanguage,
            CancellationToken cancellationToken = default);
    }
}
