using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MVC.BLL.DTOs.Notifications;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
using MVC.DAL.Enums;
using MVC.PL.ViewModels.Notifications;

using Microsoft.Extensions.Localization;
using MVC.PL.Security;
namespace MVC.PL.Controllers
{
    // يخدم المريض (/Patient/Notifications) والدكتور (/Doctor/Notifications) والأدمن (/Admin/Notifications)
    [Authorize(Roles = AppRoles.Patient + "," + AppRoles.Doctor + "," + AppRoles.Admin)]
    [Route("{area:regex(^(Patient|Doctor|Admin)$)}/Notifications")]
    [Route("Notifications")]
    public class NotificationsController : Controller
    {
        private readonly INotificationService _notificationService;
        private readonly IStringLocalizer<SharedResource> L;

        public NotificationsController(INotificationService notificationService, IStringLocalizer<SharedResource> localizer)
        {
            _notificationService = notificationService;
            L = localizer;
        }

        [HttpGet("")]
        public async Task<IActionResult> Index(int page = 1, string? filter = null, CancellationToken cancellationToken = default)
        {
            const int pageSize = 20;
            var unreadOnly = filter == "unread";
            var userId = GetUserId();
            var totalCount = await _notificationService.GetInboxCountAsync(userId, cancellationToken, unreadOnly);
            var totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize));
            page = Math.Clamp(page, 1, totalPages);

            var items = await _notificationService.GetUserInboxAsync(userId, page, pageSize, cancellationToken, unreadOnly);
            var unreadCount = await _notificationService.GetUnreadCountAsync(userId, cancellationToken);

            var vm = new NotificationsIndexViewModel
            {
                Items = items,
                UnreadCount = unreadCount,
                CurrentPage = page,
                TotalPages = totalPages,
                UnreadOnly = unreadOnly,
                CurrentArea = GetCurrentArea()
            };

            return View("~/Views/Notifications/Index.cshtml", vm);
        }

        [HttpPost("MarkAsRead/{id:guid}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkAsRead(Guid id, CancellationToken cancellationToken = default)
        {
            await _notificationService.MarkAsReadAsync(id, GetUserId(), cancellationToken);
            return Redirect($"/{GetCurrentArea()}/Notifications");
        }

        [HttpPost("MarkAllAsRead")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkAllAsRead(CancellationToken cancellationToken = default)
        {
            await _notificationService.MarkAllAsReadAsync(GetUserId(), cancellationToken);
            return Redirect($"/{GetCurrentArea()}/Notifications");
        }

        [HttpPost("MarkAsUnread/{id:guid}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkAsUnread(Guid id, CancellationToken cancellationToken = default)
        {
            await _notificationService.MarkAsUnreadAsync(id, GetUserId(), cancellationToken);
            return Redirect($"/{GetCurrentArea()}/Notifications");
        }

        // الضغط على الإشعار: يتعلم مقروء ويروح لصفحة المصدر
        [HttpGet("Open/{id:guid}")]
        public async Task<IActionResult> Open(Guid id, CancellationToken cancellationToken = default)
        {
            var area = GetCurrentArea();
            var n = await _notificationService.OpenAsync(id, GetUserId(), cancellationToken);
            if (n is null)
                return Redirect($"/{area}/Notifications");

            return Redirect(TargetUrl(n, area));
        }

        // صفحة المصدر لكل نوع إشعار (حسب الـ FK اللي متسجل في الإشعار)
        private static string TargetUrl(NotificationDto n, string area)
        {
            // إشعارات الأدمن: كل نوع ليه صفحته
            switch (n.EventType)
            {
                case NotificationEventType.DoctorAwaitingApproval:
                    return "/Admin/DoctorApprovals?tab=Initial";
                case NotificationEventType.DocumentReplacementSubmitted:
                    return "/Admin/DoctorApprovals?tab=Replacements";
                case NotificationEventType.ProfileChangeRequested:
                    return "/Admin/ChangeRequests";
                case NotificationEventType.SupportMessageFromUser:
                    return "/Admin/SupportInbox";
            }

            if (n.ChatThreadId.HasValue)
                return $"/{area}/Chats?threadId={n.ChatThreadId}";

            if (n.EventType == NotificationEventType.SupportMessageReceived)
                return $"/{area}/Support"; // كل حساب له محادثة دعم واحدة

            if (area == AppRoles.Patient)
            {
                if (n.ScanOrderId.HasValue)
                    return $"/Patient/MedicalProfile?scanOrderId={n.ScanOrderId}";
                if (n.EventType == NotificationEventType.MedicationReminder)
                    return "/Patient/Medications";
                if (n.PrescriptionId.HasValue)
                    return $"/Patient/Prescriptions?id={n.PrescriptionId}";
            }

            // إشعارات المواعيد: صفحة المواعيد لسه مش متعملة (عضو 3) - نفضل في صفحة الإشعارات لحد ما تخلص
            return $"/{area}/Notifications";
        }

        [HttpGet("UnreadCount")]
        public async Task<IActionResult> UnreadCount(CancellationToken cancellationToken = default)
        {
            var count = await _notificationService.GetUnreadCountAsync(GetUserId(), cancellationToken);
            return Json(new { count });
        }

        [HttpGet("Preferences")]
        public async Task<IActionResult> Preferences(CancellationToken cancellationToken = default)
        {
            var prefs = await _notificationService.GetUserPreferencesAsync(
                GetUserId(),
                GetCurrentArea(),
                cancellationToken);

            var vm = new NotificationPreferencesViewModel
            {
                CurrentArea = GetCurrentArea(),
                ShowSms = GetCurrentArea() != AppRoles.Admin, // الأدمن مالوش رقم موبايل
                Items = prefs.Select(p => new NotificationPreferenceItemViewModel
                {
                    EventType = p.EventType,
                    EmailEnabled = p.EmailEnabled,
                    InAppEnabled = p.InAppEnabled,
                    SmsEnabled = p.SmsEnabled
                }).ToList()
            };

            return View("~/Views/Notifications/Preferences.cshtml", vm);
        }

        [HttpPost("Preferences")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Preferences(
            NotificationPreferencesViewModel model,
            CancellationToken cancellationToken = default)
        {
            var dtos = model.Items.Select(i => new NotificationPreferenceDto
            {
                EventType = i.EventType,
                EmailEnabled = i.EmailEnabled,
                InAppEnabled = i.InAppEnabled,
                SmsEnabled = i.SmsEnabled
            }).ToList();

            await _notificationService.UpdateUserPreferencesAsync(
                GetUserId(),
                GetCurrentArea(),
                dtos,
                cancellationToken);

            // The toggles save by themselves from the page (fetch) - no reload
            if (MVC.PL.Hubs.SupportBroadcaster.IsAjax(Request))
                return Json(new { ok = true });

            this.Flash(L["Notification preferences saved."]);
            return Redirect($"/{GetCurrentArea()}/Notifications/Preferences");
        }

        private string GetUserId()
            => User.FindFirstValue(ClaimTypes.NameIdentifier)
               ?? throw new UnauthorizedAccessException();

        // الـ Area من الـ Role (مش من الـ URL) عشان محدش يفتح صفحة Role تاني
        private string GetCurrentArea()
            => User.IsInRole(AppRoles.Admin) ? AppRoles.Admin
             : User.IsInRole(AppRoles.Doctor) ? AppRoles.Doctor
             : AppRoles.Patient;
    }
}