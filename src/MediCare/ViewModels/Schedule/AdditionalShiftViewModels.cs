using System.ComponentModel.DataAnnotations;
using MVC.BLL.DTOs.Clinics;
using MVC.BLL.DTOs.Schedule;

namespace MVC.PL.ViewModels.Schedule
{
    // The add / edit extra shift form
    public class AdditionalShiftFormViewModel
    {
        public Guid? Id { get; set; } // null means a new one

        [Required(ErrorMessage = "Choose a clinic.")]
        public Guid? ClinicId { get; set; }

        [Required(ErrorMessage = "Choose the date.")]
        public DateOnly? Date { get; set; }

        [Required(ErrorMessage = "Enter the start and end time.")]
        public TimeOnly? StartTime { get; set; }

        [Required(ErrorMessage = "Enter the start and end time.")]
        public TimeOnly? EndTime { get; set; }

        [Required(ErrorMessage = "Enter a valid number of patients.")]
        [Range(1, 200, ErrorMessage = "Enter a valid number of patients.")]
        public int? MaxPatients { get; set; }
    }

    // Everything the page shows: the table + the form
    public class AdditionalShiftsPageViewModel
    {
        public List<AdditionalShiftListItemDto> Items { get; set; } = new();
        public List<ClinicListItemDto> Clinics { get; set; } = new();
        public AdditionalShiftFormViewModel Form { get; set; } = new();
    }
}