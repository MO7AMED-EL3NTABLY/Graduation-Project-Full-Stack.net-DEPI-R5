using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
using MVC.PL.ViewModels.Dashboard;

namespace MVC.PL.Areas.Doctor.Controllers;

[Area("Doctor")]
[Authorize(Roles = AppRoles.Doctor)]
public class HomeController : Controller
{
    private readonly IDoctorQueueService _queue;
    private readonly INotificationService _notifications;
    private readonly IChatService _chats;

    public HomeController(
        IDoctorQueueService queue,
        INotificationService notifications,
        IChatService chats)
    {
        _queue = queue;
        _notifications = notifications;
        _chats = chats;
    }

    public async Task<IActionResult> Index()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Challenge();

        var vm = new DoctorDashboardViewModel
        {
            TodayQueue = await _queue.GetTodayQueueAsync(userId),
            UnreadNotifications = await _notifications.GetUnreadCountAsync(userId),
            ActiveChats = (await _chats.GetUserThreadsAsync(userId)).Count
        };

        return View(vm);
    }
}