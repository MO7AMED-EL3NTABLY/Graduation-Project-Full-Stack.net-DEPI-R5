using MVC.BLL.DTOs;
using MVC.BLL.DTOs.Booking;

namespace MVC.BLL.Interfaces;

public interface IAppointmentService
{
    Task<ConfirmResultDto> ConfirmHoldAsync(Guid holdId, string patientId);
    Task<AppointmentConfirmationDto?> GetConfirmationAsync(Guid appointmentId, string patientId);
}