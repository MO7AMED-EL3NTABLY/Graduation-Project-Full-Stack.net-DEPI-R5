using MVC.BLL.Common;
using MVC.BLL.DTOs.Schedule;

namespace MVC.BLL.Interfaces
{
    public interface IShiftExceptionService
    {
        Task<List<ShiftExceptionListItemDto>> GetAllAsync(string doctorId);
        Task<ServiceResult> CreateAsync(string doctorId, ShiftExceptionInputDto input);
        Task<ServiceResult> DeleteAsync(string doctorId, Guid shiftExceptionId);
    }
}