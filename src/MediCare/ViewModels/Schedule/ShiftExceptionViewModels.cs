using System.ComponentModel.DataAnnotations;
using MVC.BLL.DTOs.Schedule;
using MVC.DAL.Enums;

namespace MVC.PL.ViewModels.Schedule
{
    // The add exception form
    public class ShiftExceptionFormViewModel
    {
        [Required(ErrorMessage = "Choose a shift.")]
        public Guid? ShiftId { get; set; }

        [Required(ErrorMessage = "Choose the date.")]
        public DateOnly? Date { get; set; }

        [Required(ErrorMessage = "Choose the exception type.")]
        public ShiftExceptionType? ExceptionType { get; set; }

        // Only for special hours, so the service checks them
        public TimeOnly? StartTime { get; set; }
        public TimeOnly? EndTime { get; set; }

        [StringLength(500, ErrorMessage = "The reason is too long.")]
        public string? Reason { get; set; }
    }

    // Everything the page shows: the table + the form
    public class ShiftExceptionsPageViewModel
    {
        public List<ShiftExceptionListItemDto> Items { get; set; } = new();
        public List<ShiftListItemDto> Shifts { get; set; } = new();
        public ShiftExceptionFormViewModel Form { get; set; } = new();
    }
}