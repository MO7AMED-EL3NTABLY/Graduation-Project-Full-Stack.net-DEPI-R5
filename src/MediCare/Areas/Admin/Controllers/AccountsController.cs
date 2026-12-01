using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using MVC.BLL.DTOs.Accounts;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
using MVC.DAL.Entities.Accounts;
using MVC.PL.Security;
using MVC.PL.ViewModels.Accounts;

namespace MVC.PL.Areas.Admin.Controllers
{
    // Admin management of user accounts
    [Area("Admin")]
    [Authorize(Roles = AppRoles.Admin)]
    [AutoValidateAntiforgeryToken]
    public class AccountsController : Controller
    {
        private readonly IAdminAccountService _accounts;
        private readonly UserManager<ApplicationUser> _users;
        private readonly IStringLocalizer<SharedResource> L;

        public AccountsController(IAdminAccountService accounts, UserManager<ApplicationUser> users,
            IStringLocalizer<SharedResource> localizer)
        {
            _accounts = accounts;
            _users = users;
            L = localizer;
        }

        [HttpGet]
        public async Task<IActionResult> Index() =>
            View(new AdminAccountsPageViewModel { Items = await _accounts.GetAllAsync() });

        [HttpPost]
        public async Task<IActionResult> Create([Bind(Prefix = "Form")] CreateAdminViewModel model)
        {
            if (ModelState.IsValid)
            {
                var result = await _accounts.CreateAdminAsync(new CreateAdminDto
                {
                    FullName = model.FullName,
                    Email = model.Email,
                    Password = model.Password
                });
                if (result.Succeeded)
                {
                    this.Flash(L["The admin account was created."]);
                    return RedirectToAction(nameof(Index));
                }
                ModelState.AddErrors(result, L);
            }

            // Something is wrong: show the page again with what the admin typed
            var page = new AdminAccountsPageViewModel
            {
                Items = await _accounts.GetAllAsync(),
                Form = model
            };
            return View(nameof(Index), page);
        }

        [HttpPost]
        public async Task<IActionResult> SetActive(string id, bool isActive, string? cancellationReason)
        {
            var currentAdminId = _users.GetUserId(User)!;
            var result = await _accounts.SetActiveAsync(id, isActive, currentAdminId, cancellationReason);
            this.FlashResult(result, "The account was updated.", L);
            return RedirectToAction(nameof(Index));
        }
    }
}