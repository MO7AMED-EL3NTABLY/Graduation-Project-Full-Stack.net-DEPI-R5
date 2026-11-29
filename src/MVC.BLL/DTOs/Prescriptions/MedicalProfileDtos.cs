using MVC.DAL.Enums;

namespace MVC.BLL.DTOs.Prescriptions
{
    // Patient - Medical profile page (Figma P09)
    public class MedicalProfileDto
    {
        public bool ShareMedicalProfile { get; set; }
        public DateOnly DateOfBirth { get; set; }
        public int Age { get; set; }
        public Gender Gender { get; set; }
        public List<ProfileConditionDto> Conditions { get; set; } = new();
        public List<ProfileDocumentDto> Documents { get; set; } = new();
        public List<OpenScanOrderDto> ScanOrders { get; set; } = new(); // Orders the patient can upload results for
    }

    // A condition name shown once even if several doctors recorded it (Spec §8.4)
    public class ProfileConditionDto
    {
        public string Name { get; set; } = string.Empty;
        public List<string> DoctorNames { get; set; } = new();
        public int LinkedPrescriptions { get; set; }
    }

    public class ProfileDocumentDto
    {
        public Guid MedicalDocumentId { get; set; }
        public string FileName { get; set; } = string.Empty;
        public string ContentType { get; set; } = string.Empty;
        public long FileSizeBytes { get; set; }
        public DateTimeOffset UploadedAtUtc { get; set; }
        public string? ScanName { get; set; } // Set when it is a scan order result
    }

    public class OpenScanOrderDto
    {
        public Guid ScanOrderId { get; set; }
        public string ScanName { get; set; } = string.Empty;
        public ScanType ScanType { get; set; }
        public string DoctorName { get; set; } = string.Empty;
        public DateTimeOffset CreatedAtUtc { get; set; }
        public int ResultCount { get; set; }
    }
}
