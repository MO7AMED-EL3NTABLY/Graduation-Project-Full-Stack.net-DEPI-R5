using MVC.DAL.Enums;

namespace MVC.BLL.DTOs.Prescriptions
{
    // Patient - Prescriptions page (Figma P07): list on the left, the selected prescription on the right
    public class PatientPrescriptionsPageDto
    {
        public List<PatientPrescriptionRowDto> Active { get; set; } = new();
        public List<PatientPrescriptionRowDto> Finished { get; set; } = new();
        public PatientPrescriptionDto? Selected { get; set; }
    }

    public class PatientPrescriptionRowDto
    {
        public Guid PrescriptionId { get; set; }
        public string Diagnosis { get; set; } = string.Empty;
        public string DoctorName { get; set; } = string.Empty;
        public TreatmentType TreatmentType { get; set; }
        public PrescriptionStatus Status { get; set; }
        public DateTimeOffset? LastDoseAtUtc { get; set; } // Active: when the current course ends
        public DateTimeOffset? FinishedAtUtc { get; set; }
        public DateTimeOffset? VisibleUntilUtc { get; set; } // NonChronic: when it disappears from the site
    }

    public class PatientPrescriptionDto
    {
        public Guid PrescriptionId { get; set; }
        public string Diagnosis { get; set; } = string.Empty;
        public string Complaint { get; set; } = string.Empty;
        public string? TreatmentNotes { get; set; }
        public string DoctorName { get; set; } = string.Empty;
        public string SpecialtyEn { get; set; } = string.Empty;
        public string SpecialtyAr { get; set; } = string.Empty;
        public DateOnly CreatedOn { get; set; }
        public TreatmentType TreatmentType { get; set; }
        public PrescriptionStatus Status { get; set; }
        public DateTimeOffset? VisibleUntilUtc { get; set; }
        public List<PatientMedicineDto> Medicines { get; set; } = new();
        public List<PatientScanOrderDto> ScanOrders { get; set; } = new();
    }

    public class PatientMedicineDto
    {
        public Guid PrescriptionMedicineId { get; set; }
        public string MedicineName { get; set; } = string.Empty;
        public string Dose { get; set; } = string.Empty;
        public string Instructions { get; set; } = string.Empty;
        public int DurationDays { get; set; }
        public List<TimeOnly> Times { get; set; } = new();
        public PrescriptionMedicineStatus Status { get; set; }
    }

    public class PatientScanOrderDto
    {
        public Guid ScanOrderId { get; set; }
        public ScanType ScanType { get; set; }
        public string ScanName { get; set; } = string.Empty;
        public string? Notes { get; set; }
        public DateTimeOffset CreatedAtUtc { get; set; }
        public List<PatientFileDto> Results { get; set; } = new();
    }

    public class PatientFileDto
    {
        public Guid MedicalDocumentId { get; set; }
        public string FileName { get; set; } = string.Empty;
        public long FileSizeBytes { get; set; }
    }

    // Doctor - prescription details: same data + whose it is (D-04 #8)
    public class DoctorPrescriptionDto : PatientPrescriptionDto
    {
        public string PatientName { get; set; } = string.Empty;
        public bool IsMine { get; set; } // False = another doctor's, view only
        public List<string> ConditionNames { get; set; } = new();
    }
}
