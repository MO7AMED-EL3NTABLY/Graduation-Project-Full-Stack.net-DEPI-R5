using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
using MVC.PL.ViewModels.Dashboard;

namespace MVC.PL.Areas.Patient.Controllers;

[Area("Patient")]
[Authorize(Roles = AppRoles.Patient)]
public class HomeController : Controller
{
    private readonly IMyAppointmentsService _appointments;
    private readonly INotificationService _notifications;
    private readonly IChatService _chats;

    public HomeController(
        IMyAppointmentsService appointments,
        INotificationService notifications,
        IChatService chats)
    {
        _appointments = appointments;
        _notifications = notifications;
        _chats = chats;
    }

    public async Task<IActionResult> Index()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Challenge();

        var upcoming = await _appointments.GetMyAppointmentsAsync(userId, upcoming: true);
        var unread = await _notifications.GetUnreadCountAsync(userId);
        var threads = await _chats.GetUserThreadsAsync(userId);

        var vm = new PatientDashboardViewModel
        {
            UpcomingCount = upcoming.Count,
            UnreadNotifications = unread,
            ActiveChats = threads.Count,
            NextAppointment = upcoming.FirstOrDefault(),
            UpcomingAppointments = upcoming.Take(4).ToList()
        };

        return View(vm);
    }
}