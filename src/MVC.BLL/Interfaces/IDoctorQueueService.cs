using MVC.BLL.DTOs;

namespace MVC.BLL.Interfaces;

public interface IDoctorQueueService
{
    Task<DoctorQueueDto> GetTodayQueueAsync(string doctorId);
    Task<(bool Success, string? Error)> CompleteAsync(string doctorId, Guid appointmentId);
}