using System.ComponentModel.DataAnnotations;
using MVC.BLL.DTOs.Schedule;

namespace MVC.PL.ViewModels.Schedule
{
    // The add vacation form
    public class VacationFormViewModel
    {
        [Required(ErrorMessage = "Choose the start date.")]
        public DateOnly? StartDate { get; set; }

        [Required(ErrorMessage = "Choose the end date.")]
        public DateOnly? EndDate { get; set; }

        // Optional; stored on the appointments the vacation cancels (empty -> NULL)
        [StringLength(500, ErrorMessage = "The reason is too long.")]
        public string? Reason { get; set; }
    }

    // Everything the page shows: the table + the form
    public class VacationsPageViewModel
    {
        public List<VacationListItemDto> Items { get; set; } = new();
        public VacationFormViewModel Form { get; set; } = new();
    }
}