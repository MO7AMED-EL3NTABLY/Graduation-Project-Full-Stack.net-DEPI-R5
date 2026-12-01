using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using MVC.BLL.DTOs.Clinics;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
using MVC.DAL.Entities.Accounts;
using MVC.PL.Security;
using MVC.PL.ViewModels.Clinics;

namespace MVC.PL.Areas.Doctor.Controllers
{
    // The doctor's clinics and visit fees
    [Area("Doctor")]
    [Authorize(Roles = AppRoles.Doctor)]
    [AutoValidateAntiforgeryToken]
    public class ClinicsController : Controller
    {
        private readonly IClinicService _clinics;
        private readonly UserManager<ApplicationUser> _users;
        private readonly IStringLocalizer<SharedResource> L;

        public ClinicsController(IClinicService clinics, UserManager<ApplicationUser> users, IStringLocalizer<SharedResource> localizer)
        {
            _clinics = clinics;
            _users = users;
            L = localizer;
        }

        private string DoctorId => _users.GetUserId(User)!;

        [HttpGet]
        public async Task<IActionResult> Index(Guid? id = null)
        {
            var form = new ClinicFormViewModel();

            // With an id, the form is filled with that clinic for editing
            if (id is not null)
            {
                var clinic = await _clinics.GetAsync(DoctorId, id.Value);
                if (clinic is null)
                    return NotFound();

                form = new ClinicFormViewModel
                {
                    Id = clinic.DoctorLocationId,
                    Name = clinic.Name,
                    LocationType = clinic.LocationType,
                    Governorate = clinic.Governorate,
                    City = clinic.City,
                    Address = clinic.Address,
                    VisitFee = clinic.VisitFee
                };
            }

            return View(await BuildPageAsync(form));
        }

        [HttpPost]
        public async Task<IActionResult> Save([Bind(Prefix = "Form")] ClinicFormViewModel model)
        {
            if (ModelState.IsValid)
            {
                var input = new ClinicInputDto
                {
                    Name = model.Name,
                    LocationType = model.LocationType,
                    Governorate = model.Governorate,
                    City = model.City,
                    Address = model.Address,
                    VisitFee = model.VisitFee!.Value
                };

                var result = model.Id is null
                    ? await _clinics.CreateAsync(DoctorId, input)
                    : await _clinics.UpdateAsync(DoctorId, model.Id.Value, input);

                if (result.Succeeded)
                {
                    this.Flash(L[model.Id is null ? "The clinic was added." : "The clinic was updated."]);
                    return RedirectToAction(nameof(Index));
                }
                ModelState.AddErrors(result, L);
            }

            // Something is wrong: show the page again with what the doctor typed
            return View(nameof(Index), await BuildPageAsync(model));
        }

        [HttpPost]
        public async Task<IActionResult> SetActive(Guid id, bool isActive, string? cancellationReason)
        {
            var result = await _clinics.SetActiveAsync(DoctorId, id, isActive, cancellationReason);
            this.FlashResult(result, isActive ? "The clinic was activated." : "The clinic was deactivated.", L);
            return RedirectToAction(nameof(Index));
        }

        private async Task<ClinicsPageViewModel> BuildPageAsync(ClinicFormViewModel form) => new()
        {
            Items = await _clinics.GetAllAsync(DoctorId),
            Form = form
        };
    }
}