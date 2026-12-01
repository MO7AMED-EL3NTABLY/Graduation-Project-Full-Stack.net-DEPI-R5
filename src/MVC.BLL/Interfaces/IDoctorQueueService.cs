using MVC.BLL.DTOs;
using MVC.BLL.DTOs.Booking;

namespace MVC.BLL.Interfaces;

public interface IDoctorQueueService
{
    Task<DoctorQueueDto> GetTodayQueueAsync(string doctorId);
}