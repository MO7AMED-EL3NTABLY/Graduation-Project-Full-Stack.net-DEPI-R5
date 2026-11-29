using MVC.BLL.DTOs;

namespace MVC.BLL.Interfaces;

public interface IMyAppointmentsService
{
    Task<IReadOnlyList<MyAppointmentDto>> GetMyAppointmentsAsync(string patientId, bool upcoming);
    Task<CancelResultDto> CancelAsync(Guid appointmentId, string patientId);
}