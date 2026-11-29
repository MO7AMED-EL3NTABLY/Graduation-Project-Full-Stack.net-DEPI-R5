namespace MVC.BLL.Interfaces;

public interface IAppointmentMaintenanceService
{
    Task<(int MarkedMissed, int HoldsRemoved)> RunAsync();
}