using MVC.BLL.DTOs;
using MVC.BLL.DTOs.Accounts;
using MVC.BLL.DTOs.Booking;

namespace MVC.PL.ViewModels.Booking;

public class DoctorsIndexViewModel
{
    public PagedResult<DoctorListItemDto> Doctors { get; set; } = null!;
    public IReadOnlyList<SpecialtyDto> Specialties { get; set; } = new List<SpecialtyDto>();
    public string? Search { get; set; }
    public Guid? SpecialtyId { get; set; }
}