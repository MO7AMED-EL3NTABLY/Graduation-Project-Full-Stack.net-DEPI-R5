using MVC.DAL.Enums;

namespace MVC.BLL.DTOs.Prescriptions
{
    // Doctor - Visit page: the appointment + the patient's record this doctor may see (D-04 #8)
    public class VisitDto
    {
        // Appointment
        public Guid AppointmentId { get; set; }
        public AppointmentStatus Status { get; set; }
        public DateOnly AppointmentDate { get; set; }
        public TimeOnly ShiftStart { get; set; }
        public TimeOnly ShiftEnd { get; set; }
        public DateTimeOffset BookedAtUtc { get; set; }
        public decimal VisitFee { get; set; }
        public bool CanPrescribe { get; set; } // Today's visit -> New / Renew / Finish buttons

        // Patient
        public string PatientName { get; set; } = string.Empty;
        public int Age { get; set; }
        public Gender Gender { get; set; }
        public string? MaskedPhone { get; set; }
        public bool ShareMedicalProfile { get; set; }

        // Record
        public List<VisitConditionDto> Conditions { get; set; } = new();
        public List<VisitPrescriptionDto> Prescriptions { get; set; } = new();
        public List<VisitDocumentDto> Documents { get; set; } = new();
        public List<DateOnly> PreviousVisits { get; set; } = new(); // Earlier completed visits with this doctor
    }

    public class VisitConditionDto
    {
        public Guid PatientConditionId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string CreatedByDoctorName { get; set; } = string.Empty;
        public bool IsMine { get; set; }
    }

    public class VisitPrescriptionDto
    {
        public Guid PrescriptionId { get; set; }
        public string Diagnosis { get; set; } = string.Empty;
        public string DoctorName { get; set; } = string.Empty;
        public bool IsMine { get; set; } // Only the creating doctor can act on it
        public TreatmentType TreatmentType { get; set; }
        public PrescriptionStatus Status { get; set; }
        public int MedicineCount { get; set; }
        public int ScanOrderCount { get; set; }
        public DateOnly CreatedOn { get; set; } // Date of the visit that created it
    }

    public class VisitDocumentDto
    {
        public Guid MedicalDocumentId { get; set; }
        public string FileName { get; set; } = string.Empty;
        public string? ScanName { get; set; } // Null for a report the patient uploaded without an order
        public DateTimeOffset UploadedAtUtc { get; set; }
    }
}
