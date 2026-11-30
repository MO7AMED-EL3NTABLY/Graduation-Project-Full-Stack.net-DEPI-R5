using MVC.DAL.Enums;

namespace MVC.BLL.DTOs.Prescriptions
{
    // Data the doctor sends when creating a New Prescription during a visit
    // No DoctorId: it comes from the logged-in user. No PatientId: it comes from the Appointment
    public class CreatePrescriptionDto
    {
        public Guid AppointmentId { get; set; } // The visit being handled - the prescription completes it
        public string Diagnosis { get; set; } = string.Empty;
        public string Complaint { get; set; } = string.Empty;
        public string? TreatmentNotes { get; set; }
        public TreatmentType TreatmentType { get; set; } // Chosen by the doctor only (no AI)
        public List<CreatePrescriptionMedicineDto> Medicines { get; set; } = new();

        // Chronic only - rejected by the service for NonChronic prescriptions
        public List<Guid> ExistingConditionIds { get; set; } = new(); // Conditions already in the patient's profile
        public List<string> NewConditionNames { get; set; } = new(); // New conditions created by this doctor

        // Lab tests / scans ordered with the prescription (Figma D04: Scan & lab orders)
        public List<ScanOrderInputDto> ScanOrders { get; set; } = new();
    }

    // One medicine in the prescription
    public class CreatePrescriptionMedicineDto : IMedicineInput
    {
        public string MedicineName { get; set; } = string.Empty;
        public string Dose { get; set; } = string.Empty; // Includes the unit
        public int DurationDays { get; set; } // Must be greater than zero
        public string Instructions { get; set; } = string.Empty; // Before/after food...
        public List<TimeOnly> Times { get; set; } = new(); // Daily dose times (Cairo time) - at least one
    }

    // Data the doctor's New Prescription page needs to show
    public class PrescriptionFormDto
    {
        public Guid AppointmentId { get; set; }
        public string PatientName { get; set; } = string.Empty;
        public DateOnly AppointmentDate { get; set; }
        public bool ShareMedicalProfile { get; set; }
        public List<ConditionOptionDto> Conditions { get; set; } = new(); // Conditions this doctor may link
    }

    // A patient condition the doctor can link to a chronic prescription
    public class ConditionOptionDto
    {
        public Guid PatientConditionId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string CreatedByDoctorName { get; set; } = string.Empty;
        public bool IsMine { get; set; } // Created by the current doctor
    }

    // Medicine fields shared by New and Renew
    public interface IMedicineInput
    {
        string MedicineName { get; }
        string Dose { get; }
        int DurationDays { get; }
        string Instructions { get; }
        List<TimeOnly> Times { get; }
    }

    // ================= Renew =================

    // What the doctor sends when renewing: every active medicine (kept or stopped) + new ones
    public class RenewPrescriptionDto
    {
        public Guid AppointmentId { get; set; } // Today's visit - the renewal completes it
        public Guid PrescriptionId { get; set; }
        public List<RenewMedicineDto> Medicines { get; set; } = new();
    }

    public class RenewMedicineDto : IMedicineInput
    {
        public Guid? PrescriptionMedicineId { get; set; } // Null = a new medicine
        public bool Stop { get; set; } // Existing medicine stopped in this renewal
        public string MedicineName { get; set; } = string.Empty; // Used for new medicines only
        public string Dose { get; set; } = string.Empty;
        public int DurationDays { get; set; }
        public string Instructions { get; set; } = string.Empty;
        public List<TimeOnly> Times { get; set; } = new();
    }

    // Data the Renew page shows
    public class RenewFormDto
    {
        public Guid AppointmentId { get; set; }
        public Guid PrescriptionId { get; set; }
        public string PatientName { get; set; } = string.Empty;
        public string Diagnosis { get; set; } = string.Empty;
        public TreatmentType TreatmentType { get; set; } // Locked: set when the prescription was created
        public List<string> ConditionNames { get; set; } = new();
        public DateOnly CreatedOn { get; set; }
        public List<RenewMedicineFormDto> Medicines { get; set; } = new(); // Active ones; for a finished prescription, its last medicines (fix 5)
    }

    public class RenewMedicineFormDto
    {
        public Guid PrescriptionMedicineId { get; set; }
        public string MedicineName { get; set; } = string.Empty;
        public string Dose { get; set; } = string.Empty;
        public int DurationDays { get; set; }
        public string Instructions { get; set; } = string.Empty;
        public List<TimeOnly> Times { get; set; } = new();
    }

    // ================= Scan orders =================

    // One lab test or radiology scan request
    public class ScanOrderInputDto
    {
        public ScanType ScanType { get; set; }
        public string ScanName { get; set; } = string.Empty;
        public string? Notes { get; set; }
    }

    // A scan order added from the Visit page to one of the doctor's prescriptions
    public class AddScanOrderDto : ScanOrderInputDto
    {
        public Guid AppointmentId { get; set; } // Today's visit
        public Guid PrescriptionId { get; set; }
    }
}
