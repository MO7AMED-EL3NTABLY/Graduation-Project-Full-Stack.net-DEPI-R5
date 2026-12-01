using MVC.BLL.DTOs;
using MVC.BLL.DTOs.Accounts;
using MVC.BLL.DTOs.Booking;

namespace MVC.BLL.Interfaces;

public interface IDoctorService
{
    Task<PagedResult<DoctorListItemDto>> SearchAsync(DoctorSearchFilterDto filter);
    Task<DoctorDetailsDto?> GetDetailsAsync(string doctorId);
    Task<IReadOnlyList<SpecialtyDto>> GetActiveSpecialtiesAsync();
}