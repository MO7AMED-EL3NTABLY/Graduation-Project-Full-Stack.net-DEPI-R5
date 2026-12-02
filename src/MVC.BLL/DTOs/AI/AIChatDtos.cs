namespace MVC.BLL.DTOs.AI
{
    // Module 8 - the temporary AI chats. Nothing here is saved in the database (Design Doc §11.1):
    // the browser keeps the conversation in memory and sends it back with every message

    // One earlier message of the temporary chat (Role = "user" or "assistant")
    public class AIChatTurnDto
    {
        public string Role { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
    }

    // ---------- Ask AI on Medicine + Report explanation (one shared chat) ----------

    public class AIChatRequestDto
    {
        public List<AIChatTurnDto> History { get; set; } = new();

        public string? Message { get; set; }

        // Set when the patient asks from the Ask AI button beside a prescribed medicine
        public Guid? PrescriptionMedicineId { get; set; }

        // Set when the patient asks to explain one of their uploaded MedicalDocuments
        public Guid? MedicalDocumentId { get; set; }
    }

    public class AIChatReplyDto
    {
        public string Reply { get; set; } = string.Empty;
    }

    // Data for the AI assistant page (Figma P10)
    public class AIAssistantPageDto
    {
        public List<AIMedicineItemDto> Medicines { get; set; } = new();
        public List<AIReportItemDto> Reports { get; set; } = new();

        // The medicine or report the page was opened for (Ask AI button) - null otherwise
        public AIMedicineItemDto? StartMedicine { get; set; }
        public AIReportItemDto? StartReport { get; set; }
    }

    public class AIMedicineItemDto
    {
        public Guid PrescriptionMedicineId { get; set; }
        public string MedicineName { get; set; } = string.Empty;
        public string Dose { get; set; } = string.Empty;
    }

    public class AIReportItemDto
    {
        public Guid MedicalDocumentId { get; set; }
        public string FileName { get; set; } = string.Empty;
        public string? ScanName { get; set; } // Set when it is the result of a scan order
    }

    // ---------- Emergency Assistant (its own separate chat) ----------

    public class EmergencyChatRequestDto
    {
        public List<AIChatTurnDto> History { get; set; } = new();
        public string? Message { get; set; }
    }

    public class EmergencyReplyDto
    {
        public string FirstSentence { get; set; } = string.Empty; // Always "اتصل بالإسعاف 123."
        public List<string> Steps { get; set; } = new();          // First-aid steps while waiting
        public List<string> DangerSigns { get; set; } = new();    // Signs that need emergency care now
        public List<string> ConditionsConsidered { get; set; } = new(); // The patient's recorded chronic conditions
    }
}
