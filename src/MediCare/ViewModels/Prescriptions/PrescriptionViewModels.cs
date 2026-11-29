using System.ComponentModel.DataAnnotations;
using MVC.BLL.DTOs.Prescriptions;
using MVC.DAL.Enums;

namespace MVC.PL.ViewModels.Prescriptions
{
    // Doctor - New Prescription page (Figma: D04 Prescription form)
    public class CreatePrescriptionViewModel
    {
        public Guid AppointmentId { get; set; }

        // Nullable so nothing is pre-selected: the doctor must choose (Spec §8.4)
        [Required(ErrorMessage = "Choose the treatment type.")]
        public TreatmentType? TreatmentType { get; set; }

        [Required(ErrorMessage = "Diagnosis is required.")]
        public string Diagnosis { get; set; } = string.Empty;

        [Required(ErrorMessage = "Complaint is required.")]
        public string Complaint { get; set; } = string.Empty;

        public string? TreatmentNotes { get; set; }

        public List<MedicineInputViewModel> Medicines { get; set; } = new();
        public List<Guid> ExistingConditionIds { get; set; } = new();
        public List<string> NewConditionNames { get; set; } = new();
        public List<ScanOrderInputViewModel> ScanOrders { get; set; } = new();

        // Display only (filled by the controller, never bound from the form)
        public PrescriptionFormDto Form { get; set; } = new();

        public CreatePrescriptionDto ToDto() => new()
        {
            AppointmentId = AppointmentId,
            TreatmentType = TreatmentType!.Value,
            Diagnosis = Diagnosis,
            Complaint = Complaint,
            TreatmentNotes = TreatmentNotes,
            ExistingConditionIds = ExistingConditionIds,
            NewConditionNames = NewConditionNames,
            ScanOrders = ScanOrders.Select(o => o.ToDto()).ToList(),
            Medicines = Medicines.Select(m => new CreatePrescriptionMedicineDto
            {
                MedicineName = m.MedicineName ?? string.Empty,
                Dose = m.Dose ?? string.Empty,
                DurationDays = m.DurationDays ?? 0,
                Instructions = m.Instructions ?? string.Empty,
                Times = m.Times
            }).ToList()
        };
    }

    // One medicine row - the service checks the values (one message per rule instead of one per row)
    public class MedicineInputViewModel
    {
        public string? MedicineName { get; set; }
        public string? Dose { get; set; }
        public int? DurationDays { get; set; }
        public string? Instructions { get; set; }
        public List<TimeOnly> Times { get; set; } = new();
    }

    // Doctor - Renew page (Figma: D08 Renew prescription)
    public class RenewPrescriptionViewModel
    {
        public Guid AppointmentId { get; set; }
        public Guid PrescriptionId { get; set; }
        public List<RenewMedicineInputViewModel> Medicines { get; set; } = new();

        // Display only
        public RenewFormDto Form { get; set; } = new();

        public RenewPrescriptionDto ToDto() => new()
        {
            AppointmentId = AppointmentId,
            PrescriptionId = PrescriptionId,
            Medicines = Medicines.Select(m => new RenewMedicineDto
            {
                PrescriptionMedicineId = m.PrescriptionMedicineId,
                Stop = m.Stop,
                MedicineName = m.MedicineName ?? string.Empty,
                Dose = m.Dose ?? string.Empty,
                DurationDays = m.DurationDays ?? 0,
                Instructions = m.Instructions ?? string.Empty,
                Times = m.Times
            }).ToList()
        };

        // First load: every active medicine as it is now
        public static RenewPrescriptionViewModel From(RenewFormDto form) => new()
        {
            AppointmentId = form.AppointmentId,
            PrescriptionId = form.PrescriptionId,
            Form = form,
            Medicines = form.Medicines.Select(m => new RenewMedicineInputViewModel
            {
                PrescriptionMedicineId = m.PrescriptionMedicineId,
                MedicineName = m.MedicineName,
                Dose = m.Dose,
                DurationDays = m.DurationDays,
                Instructions = m.Instructions,
                Times = m.Times
            }).ToList()
        };
    }

    // One medicine row on the Renew page - existing (has an Id) or new
    public class RenewMedicineInputViewModel : MedicineInputViewModel
    {
        public Guid? PrescriptionMedicineId { get; set; }
        public bool Stop { get; set; }
    }

    // One lab test / scan row - the service checks the values
    public class ScanOrderInputViewModel
    {
        public ScanType? ScanType { get; set; }
        public string? ScanName { get; set; }
        public string? Notes { get; set; }

        public ScanOrderInputDto ToDto() => new()
        {
            ScanType = ScanType ?? (MVC.DAL.Enums.ScanType)(-1), // Not chosen -> rejected by the service
            ScanName = ScanName ?? string.Empty,
            Notes = Notes
        };
    }

    // Visit page - Scan order dialog
    public class AddScanOrderViewModel : ScanOrderInputViewModel
    {
        public Guid AppointmentId { get; set; }
        public Guid PrescriptionId { get; set; }

        public AddScanOrderDto ToAddDto() => new()
        {
            AppointmentId = AppointmentId,
            PrescriptionId = PrescriptionId,
            ScanType = ScanType ?? (MVC.DAL.Enums.ScanType)(-1),
            ScanName = ScanName ?? string.Empty,
            Notes = Notes
        };
    }
}
