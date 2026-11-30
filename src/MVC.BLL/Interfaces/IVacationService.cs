using MVC.BLL.Common;
using MVC.BLL.DTOs.Schedule;

namespace MVC.BLL.Interfaces
{
    public interface IVacationService
    {
        Task<List<VacationListItemDto>> GetAllAsync(string doctorId);
        Task<ServiceResult> CreateAsync(string doctorId, VacationInputDto input);
        Task<ServiceResult> DeleteAsync(string doctorId, Guid vacationDayId);
    }
}