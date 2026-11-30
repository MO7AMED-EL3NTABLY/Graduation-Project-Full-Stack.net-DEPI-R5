using MVC.BLL.DTOs;

namespace MVC.BLL.Interfaces;

public interface IAdminAppointmentService
{
    Task<AdminAppointmentsResultDto> SearchAsync(AdminAppointmentFilterDto filter);
    Task<CancelResultDto> CancelAsync(Guid appointmentId, string adminUserId, string? reason);
}