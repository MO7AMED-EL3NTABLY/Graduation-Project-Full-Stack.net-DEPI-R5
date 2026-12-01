using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MVC.DAL.Constants;

namespace MVC.PL.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = AppRoles.Admin)]
public class SettingsController : Controller
{
    // /Admin/Settings -> goes directly to notification preferences
    public IActionResult Index() => Redirect("/Admin/Notifications/Preferences");
}