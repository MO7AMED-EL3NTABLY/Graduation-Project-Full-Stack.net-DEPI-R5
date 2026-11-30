using MVC.BLL.DTOs;

namespace MVC.BLL.Interfaces;

public interface IDoctorService
{
    Task<PagedResult<DoctorListItemDto>> SearchAsync(DoctorSearchFilterDto filter);
    Task<DoctorDetailsDto?> GetDetailsAsync(string doctorId);
    Task<IReadOnlyList<SpecialtyDto>> GetActiveSpecialtiesAsync();
}