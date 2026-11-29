using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
using MVC.PL.Security;
using MVC.PL.ViewModels.Specialties;

namespace MVC.PL.Areas.Admin.Controllers
{
    // Admin management of medical specialties
    [Area("Admin")]
    [Authorize(Roles = AppRoles.Admin)]
    [AutoValidateAntiforgeryToken]
    public class SpecialtiesController : Controller
    {
        private readonly ISpecialtyService _specialties;
        private readonly IStringLocalizer<SharedResource> L;

        public SpecialtiesController(ISpecialtyService specialties, IStringLocalizer<SharedResource> localizer)
        {
            _specialties = specialties;
            L = localizer;
        }

        [HttpGet]
        public async Task<IActionResult> Index() =>
            View(new SpecialtiesPageViewModel { Items = await _specialties.GetAllAsync() });

        [HttpPost]
        public async Task<IActionResult> Create([Bind(Prefix = "NewSpecialty")] AddSpecialtyViewModel model)
        {
            if (ModelState.IsValid)
            {
                var result = await _specialties.CreateAsync(model.NameEn, model.NameAr);
                if (result.Succeeded)
                {
                    this.Flash(L["The specialty was added."]);
                    return RedirectToAction(nameof(Index));
                }
                ModelState.AddErrors(result, L);
            }

            // Something is wrong: show the page again with what the admin typed
            var page = new SpecialtiesPageViewModel
            {
                Items = await _specialties.GetAllAsync(),
                NewSpecialty = model
            };
            return View(nameof(Index), page);
        }

        [HttpPost]
        public async Task<IActionResult> SetActive(Guid id, bool isActive)
        {
            var result = await _specialties.SetActiveAsync(id, isActive);
            this.FlashResult(result, "The specialty was updated.", L);
            return RedirectToAction(nameof(Index));
        }
    }
}