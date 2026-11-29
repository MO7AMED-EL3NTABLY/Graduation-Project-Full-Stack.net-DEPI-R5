using MVC.BLL.Common;
using MVC.BLL.DTOs.Specialties;

namespace MVC.BLL.Interfaces
{
    // Admin management of medical specialties
    public interface ISpecialtyService
    {
        Task<List<SpecialtyListItemDto>> GetAllAsync();
        Task<ServiceResult> CreateAsync(string nameEn, string nameAr);
        Task<ServiceResult> SetActiveAsync(Guid specialtyId, bool isActive);
    }
}