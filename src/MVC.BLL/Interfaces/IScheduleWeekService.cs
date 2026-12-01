using MVC.BLL.DTOs.Schedule;

namespace MVC.BLL.Interfaces
{
    public interface IScheduleWeekService
    {
        // The week (Saturday to Friday) that contains anyDay; today's week when anyDay is null
        Task<ScheduleWeekDto> GetWeekAsync(string doctorId, DateOnly? anyDay = null);
    }
}
