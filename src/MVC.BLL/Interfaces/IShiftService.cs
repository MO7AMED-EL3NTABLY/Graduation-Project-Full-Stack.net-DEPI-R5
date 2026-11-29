using MVC.BLL.Common;
using MVC.BLL.DTOs.Schedule;

namespace MVC.BLL.Interfaces
{
    public interface IShiftService
    {
        Task<List<ShiftListItemDto>> GetAllAsync(string doctorId);
        Task<ShiftListItemDto?> GetAsync(string doctorId, Guid shiftId);
        Task<ServiceResult> CreateAsync(string doctorId, ShiftInputDto input);
        Task<ServiceResult> UpdateAsync(string doctorId, Guid shiftId, ShiftInputDto input);
        Task<ServiceResult> SetActiveAsync(string doctorId, Guid shiftId, bool isActive);
    }
}