using Microsoft.EntityFrameworkCore;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Enums;

namespace MVC.BLL.Services;

public class AppointmentMaintenanceService : IAppointmentMaintenanceService
{
    private readonly MediCareDbContext _context;

    public AppointmentMaintenanceService(MediCareDbContext context)
    {
        _context = context;
    }

    public async Task<(int MarkedMissed, int HoldsRemoved)> RunAsync()
    {
        var utcNow = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(CairoTime.Now().DateTime);

        // 1) temporary holds that passed their 2 minutes
        var holdsRemoved = await _context.BookingHolds
            .Where(h => h.ExpiresAtUtc <= utcNow)
            .ExecuteDeleteAsync();

        // 2) confirmed appointments of a past day were never attended: they become Missed
        var markedMissed = await _context.Appointments
            .Where(a => a.Status == AppointmentStatus.Confirmed && a.AppointmentDate < today)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.Status, AppointmentStatus.Missed));

        return (markedMissed, holdsRemoved);
    }
}