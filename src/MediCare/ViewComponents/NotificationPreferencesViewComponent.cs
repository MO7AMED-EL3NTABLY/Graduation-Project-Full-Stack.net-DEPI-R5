using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
using MVC.PL.ViewModels.Notifications;

namespace MVC.PL.ViewComponents
{
    // "Notification preferences" card (Figma S03 Settings) - shown inside the Settings page and on the Preferences page
    public class NotificationPreferencesViewComponent : ViewComponent
    {
        private readonly INotificationService _notifications;

        public NotificationPreferencesViewComponent(INotificationService notifications)
        {
            _notifications = notifications;
        }

        public async Task<IViewComponentResult> InvokeAsync()
        {
            var user = UserClaimsPrincipal;
            var area = user.IsInRole(AppRoles.Admin) ? AppRoles.Admin
                     : user.IsInRole(AppRoles.Doctor) ? AppRoles.Doctor
                     : AppRoles.Patient;
            var userId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

            var prefs = await _notifications.GetUserPreferencesAsync(userId, area);
            var model = new NotificationPreferencesViewModel
            {
                CurrentArea = area,
                ShowSms = area != AppRoles.Admin, // Admins have no phone number
                Items = prefs.Select(p => new NotificationPreferenceItemViewModel
                {
                    EventType = p.EventType,
                    EmailEnabled = p.EmailEnabled,
                    InAppEnabled = p.InAppEnabled,
                    SmsEnabled = p.SmsEnabled
                }).ToList()
            };

            return View("~/Views/Notifications/_PreferencesCard.cshtml", model);
        }
    }
}
