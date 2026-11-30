using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
using MVC.DAL.Enums;

namespace MVC.PL.Security
{
    // A doctor who is not approved yet (Pending or Rejected) can only:
    // complete the professional profile, edit account settings / notification settings, and contact support.
    // Any other Doctor page (dashboard, schedule, clinics, chats, prescriptions...) goes back to the status page.
    // The check is on the server for every request - hiding the sidebar links alone is not authorization.
    public class DoctorApprovalGateFilter : IAsyncActionFilter
    {
        public const string ApprovedItemKey = "mc-doctor-approved";

        // Controllers a not-yet-approved doctor may open (inside /Doctor/...)
        public static readonly HashSet<string> AllowedWhileNotApproved = new(StringComparer.OrdinalIgnoreCase)
        {
            "Profile", "Settings", "Support", "Notifications"
        };

        private readonly IAccountService _accounts;

        public DoctorApprovalGateFilter(IAccountService accounts)
        {
            _accounts = accounts;
        }

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var user = context.HttpContext.User;
            var area = context.RouteData.Values["area"]?.ToString();

            if (user.IsInRole(AppRoles.Doctor) && string.Equals(area, AppRoles.Doctor, StringComparison.OrdinalIgnoreCase))
            {
                var doctorId = user.FindFirstValue(ClaimTypes.NameIdentifier);
                var status = doctorId is null ? null : await _accounts.GetDoctorApprovalStatusAsync(doctorId);
                var approved = status == ApprovalStatus.Approved;

                // The sidebar reads this to show only the allowed links
                context.HttpContext.Items[ApprovedItemKey] = approved;

                var controller = context.RouteData.Values["controller"]?.ToString() ?? "";
                if (!approved && !AllowedWhileNotApproved.Contains(controller))
                {
                    // /Account/Pending sends a rejected doctor to /Account/Rejected by itself
                    context.Result = new RedirectResult("/Account/Pending");
                    return;
                }
            }

            await next();
        }
    }
}
