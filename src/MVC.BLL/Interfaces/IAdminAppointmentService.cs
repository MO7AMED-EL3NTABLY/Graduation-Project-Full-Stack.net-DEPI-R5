using MVC.BLL.DTOs;
using MVC.BLL.DTOs.Booking;

namespace MVC.BLL.Interfaces;

public interface IAdminAppointmentService
{
    Task<AdminAppointmentsResultDto> SearchAsync(AdminAppointmentFilterDto filter);
    Task<CancelResultDto> CancelAsync(Guid appointmentId, string adminUserId, string? reason);
}