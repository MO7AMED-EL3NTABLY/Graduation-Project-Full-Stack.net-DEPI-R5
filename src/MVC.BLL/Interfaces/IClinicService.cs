using MVC.BLL.Common;
using MVC.BLL.DTOs.Clinics;

namespace MVC.BLL.Interfaces
{
    public interface IClinicService
    {
        Task<List<ClinicListItemDto>> GetAllAsync(string doctorId);
        Task<ClinicListItemDto?> GetAsync(string doctorId, Guid doctorLocationId);
        Task<ServiceResult> CreateAsync(string doctorId, ClinicInputDto input);
        Task<ServiceResult> UpdateAsync(string doctorId, Guid doctorLocationId, ClinicInputDto input);
        // reason: optional, typed by the person who deactivates; stored on the cancelled appointments (empty -> NULL)
        Task<ServiceResult> SetActiveAsync(string doctorId, Guid doctorLocationId, bool isActive, string? reason = null);
    }
}