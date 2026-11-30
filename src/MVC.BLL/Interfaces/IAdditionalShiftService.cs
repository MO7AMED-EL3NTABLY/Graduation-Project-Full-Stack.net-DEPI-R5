using MVC.BLL.Common;
using MVC.BLL.DTOs.Schedule;

namespace MVC.BLL.Interfaces
{
    public interface IAdditionalShiftService
    {
        Task<List<AdditionalShiftListItemDto>> GetAllAsync(string doctorId);
        Task<AdditionalShiftListItemDto?> GetAsync(string doctorId, Guid additionalShiftId);
        Task<ServiceResult> CreateAsync(string doctorId, AdditionalShiftInputDto input);
        Task<ServiceResult> UpdateAsync(string doctorId, Guid additionalShiftId, AdditionalShiftInputDto input);
        Task<ServiceResult> SetActiveAsync(string doctorId, Guid additionalShiftId, bool isActive);
    }
}