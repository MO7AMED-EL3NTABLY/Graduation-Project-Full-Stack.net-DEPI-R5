using MVC.BLL.DTOs;
using MVC.BLL.DTOs.Booking;

namespace MVC.PL.ViewModels.Booking;

public class BookViewModel
{
    public DoctorDetailsDto Doctor { get; set; } = null!;
    public DoctorLocationDto? SelectedLocation { get; set; }
    public IReadOnlyList<BookableDayDto> Days { get; set; } = new List<BookableDayDto>();
}