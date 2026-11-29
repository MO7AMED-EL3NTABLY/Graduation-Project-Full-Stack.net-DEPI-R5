using MVC.BLL.DTOs;

namespace MVC.BLL.Interfaces;

public interface IAdminAppointmentService
{
    Task<AdminAppointmentsResultDto> SearchAsync(AdminAppointmentFilterDto filter);
}