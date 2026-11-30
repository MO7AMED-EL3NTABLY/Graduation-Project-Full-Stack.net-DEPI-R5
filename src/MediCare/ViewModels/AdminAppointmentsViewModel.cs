using MVC.BLL.DTOs;
using MVC.DAL.Enums;

namespace MVC.PL.ViewModels;

public class AdminAppointmentsViewModel
{
    public AdminAppointmentsResultDto Result { get; set; } = null!;
    public string? Search { get; set; }
    public AppointmentStatus? Status { get; set; }
    public DateOnly? Date { get; set; }
}