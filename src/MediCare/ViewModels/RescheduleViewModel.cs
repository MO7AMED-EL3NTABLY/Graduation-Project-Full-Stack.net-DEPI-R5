using MVC.BLL.DTOs;

namespace MVC.PL.ViewModels;

public class RescheduleViewModel
{
    public RescheduleContextDto Current { get; set; } = null!;
    public DoctorDetailsDto Doctor { get; set; } = null!;
    public DoctorLocationDto? SelectedLocation { get; set; }
    public IReadOnlyList<BookableDayDto> Days { get; set; } = new List<BookableDayDto>();
}