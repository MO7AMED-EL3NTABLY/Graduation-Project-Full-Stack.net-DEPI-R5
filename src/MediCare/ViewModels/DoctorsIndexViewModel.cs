using MVC.BLL.DTOs;

namespace MVC.PL.ViewModels;

public class DoctorsIndexViewModel
{
    public PagedResult<DoctorListItemDto> Doctors { get; set; } = null!;
    public IReadOnlyList<SpecialtyDto> Specialties { get; set; } = new List<SpecialtyDto>();
    public string? Search { get; set; }
    public Guid? SpecialtyId { get; set; }
}