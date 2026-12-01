using MVC.BLL.DTOs;
using MVC.BLL.DTOs.Booking;

namespace MVC.BLL.Interfaces;

public interface IMyAppointmentsService
{
    Task<IReadOnlyList<MyAppointmentDto>> GetMyAppointmentsAsync(string patientId, bool upcoming);
    Task<CancelResultDto> CancelAsync(Guid appointmentId, string patientId);
}