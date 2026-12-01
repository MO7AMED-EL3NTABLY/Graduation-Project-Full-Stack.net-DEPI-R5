using System.ComponentModel.DataAnnotations;
using MVC.BLL.DTOs.Clinics;
using MVC.BLL.DTOs.Schedule;

namespace MVC.PL.ViewModels.Schedule
{
    // The add / edit shift form
    public class ShiftFormViewModel
    {
        public Guid? Id { get; set; } // null means a new shift

        [Required(ErrorMessage = "Choose a clinic.")]
        public Guid? ClinicId { get; set; }

        public List<DayOfWeek> Days { get; set; } = new();

        [Required(ErrorMessage = "Enter the start and end time.")]
        public TimeOnly? StartTime { get; set; }

        [Required(ErrorMessage = "Enter the start and end time.")]
        public TimeOnly? EndTime { get; set; }

        [Required(ErrorMessage = "Enter a valid number of patients.")]
        [Range(1, 200, ErrorMessage = "Enter a valid number of patients.")]
        public int? MaxPatients { get; set; }
    }

    // Everything the page shows (Figma D06): this week, the recurring shifts, the side cards + the form
    public class SchedulePageViewModel
    {
        public ScheduleWeekDto Week { get; set; } = new();
        public List<ShiftListItemDto> Items { get; set; } = new();
        public List<ClinicListItemDto> Clinics { get; set; } = new(); // For the clinic dropdown
        public List<ShiftExceptionListItemDto> Exceptions { get; set; } = new(); // coming exceptions
        public List<AdditionalShiftListItemDto> Extras { get; set; } = new();    // coming extra shifts
        public List<VacationListItemDto> Vacations { get; set; } = new();        // current and coming vacations
        public ShiftFormViewModel Form { get; set; } = new();
    }
}