using MVC.BLL.DTOs.AI;

namespace MVC.PL.ViewModels.AI
{
    // Patient - AI assistant page (Figma P10): Ask AI on Medicine + report explanation in one temporary chat
    public class AIAssistantViewModel
    {
        public List<AIMedicineItemDto> Medicines { get; set; } = new();
        public List<AIReportItemDto> Reports { get; set; } = new();

        // Opened from an Ask AI button: the chat starts by itself with this medicine or report
        public AIMedicineItemDto? StartMedicine { get; set; }
        public AIReportItemDto? StartReport { get; set; }

        public string UserInitials { get; set; } = string.Empty;
        public int RequestsPerHour { get; set; }
    }

    // Patient - Emergency assistant page (Figma P11)
    public class EmergencyViewModel
    {
        public string UserInitials { get; set; } = string.Empty;
        public int RequestsPerHour { get; set; }
    }
}
