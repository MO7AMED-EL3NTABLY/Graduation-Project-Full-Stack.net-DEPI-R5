using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using MVC.BLL.DTOs.Schedule;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
using MVC.DAL.Entities.Accounts;
using MVC.PL.Security;
using MVC.PL.ViewModels.Schedule;

namespace MVC.PL.Areas.Doctor.Controllers
{
    // The doctor's weekly shifts
    [Area("Doctor")]
    [Authorize(Roles = AppRoles.Doctor)]
    [AutoValidateAntiforgeryToken]
    public class ScheduleController : Controller
    {
        private readonly IShiftService _shifts;
        private readonly IClinicService _clinics;
        private readonly UserManager<ApplicationUser> _users;
        private readonly IStringLocalizer<SharedResource> L;

        public ScheduleController(IShiftService shifts, IClinicService clinics,
            UserManager<ApplicationUser> users, IStringLocalizer<SharedResource> localizer)
        {
            _shifts = shifts;
            _clinics = clinics;
            _users = users;
            L = localizer;
        }

        private string DoctorId => _users.GetUserId(User)!;

        [HttpGet]
        public async Task<IActionResult> Index(Guid? id = null)
        {
            var form = new ShiftFormViewModel();

            // With an id, the form is filled with that shift for editing
            if (id is not null)
            {
                var shift = await _shifts.GetAsync(DoctorId, id.Value);
                if (shift is null)
                    return NotFound();

                form = new ShiftFormViewModel
                {
                    Id = shift.ShiftId,
                    ClinicId = shift.DoctorLocationId,
                    Days = shift.Days,
                    StartTime = shift.StartTime,
                    EndTime = shift.EndTime,
                    MaxPatients = shift.MaxPatients
                };
            }

            return View(await BuildPageAsync(form));
        }

        [HttpPost]
        public async Task<IActionResult> Save([Bind(Prefix = "Form")] ShiftFormViewModel model)
        {
            if (ModelState.IsValid)
            {
                var input = new ShiftInputDto
                {
                    DoctorLocationId = model.ClinicId!.Value,
                    Days = model.Days,
                    StartTime = model.StartTime!.Value,
                    EndTime = model.EndTime!.Value,
                    MaxPatients = model.MaxPatients!.Value
                };

                var result = model.Id is null
                    ? await _shifts.CreateAsync(DoctorId, input)
                    : await _shifts.UpdateAsync(DoctorId, model.Id.Value, input);

                if (result.Succeeded)
                {
                    this.Flash(L[model.Id is null ? "The shift was added." : "The shift was updated."]);
                    return RedirectToAction(nameof(Index));
                }
                ModelState.AddErrors(result, L);
            }

            // Something is wrong: show the page again with what the doctor typed
            return View(nameof(Index), await BuildPageAsync(model));
        }

        [HttpPost]
        public async Task<IActionResult> SetActive(Guid id, bool isActive)
        {
            var result = await _shifts.SetActiveAsync(DoctorId, id, isActive);
            this.FlashResult(result, isActive ? "The shift was activated." : "The shift was deactivated.", L);
            return RedirectToAction(nameof(Index));
        }

        private async Task<SchedulePageViewModel> BuildPageAsync(ShiftFormViewModel form) => new()
        {
            Items = await _shifts.GetAllAsync(DoctorId),
            Clinics = await _clinics.GetAllAsync(DoctorId),
            Form = form
        };
    }
}