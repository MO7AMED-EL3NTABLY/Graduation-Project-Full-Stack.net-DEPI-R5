using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using MVC.BLL.DTOs.Schedule;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
using MVC.DAL.Entities.Accounts;
using MVC.DAL.Enums;
using MVC.PL.Security;
using MVC.PL.ViewModels.Schedule;

namespace MVC.PL.Areas.Doctor.Controllers
{
    // The doctor's weekly shifts, extra shifts, exceptions and vacations
    [Area("Doctor")]
    [Authorize(Roles = AppRoles.Doctor)]
    [AutoValidateAntiforgeryToken]
    public class ScheduleController : Controller
    {
        private readonly IShiftService _shifts;
        private readonly IAdditionalShiftService _extras;
        private readonly IShiftExceptionService _exceptions;
        private readonly IVacationService _vacations;
        private readonly IClinicService _clinics;
        private readonly IScheduleWeekService _week;
        private readonly UserManager<ApplicationUser> _users;
        private readonly IStringLocalizer<SharedResource> L;

        public ScheduleController(IShiftService shifts, IAdditionalShiftService extras,
            IShiftExceptionService exceptions, IVacationService vacations, IClinicService clinics,
            IScheduleWeekService week, UserManager<ApplicationUser> users, IStringLocalizer<SharedResource> localizer)
        {
            _shifts = shifts;
            _extras = extras;
            _exceptions = exceptions;
            _vacations = vacations;
            _clinics = clinics;
            _week = week;
            _users = users;
            L = localizer;
        }

        private string DoctorId => _users.GetUserId(User)!;

        // ---------- Weekly shifts ----------

        // /Doctor/Schedule?week=2026-11-14 shows the week (Saturday to Friday) that contains that date
        [HttpGet]
        public async Task<IActionResult> Index(Guid? id = null, DateOnly? week = null)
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

            return View(await BuildPageAsync(form, week));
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
        public async Task<IActionResult> SetActive(Guid id, bool isActive, string? cancellationReason)
        {
            var result = await _shifts.SetActiveAsync(DoctorId, id, isActive, cancellationReason);
            this.FlashResult(result, isActive ? "The shift was activated." : "The shift was deactivated.", L);
            return RedirectToAction(nameof(Index));
        }

        // ---------- Extra shifts ----------

        [HttpGet]
        public async Task<IActionResult> Additional(Guid? id = null)
        {
            var form = new AdditionalShiftFormViewModel();

            if (id is not null)
            {
                var shift = await _extras.GetAsync(DoctorId, id.Value);
                if (shift is null)
                    return NotFound();

                form = new AdditionalShiftFormViewModel
                {
                    Id = shift.AdditionalShiftId,
                    ClinicId = shift.DoctorLocationId,
                    Date = shift.ShiftDate,
                    StartTime = shift.StartTime,
                    EndTime = shift.EndTime,
                    MaxPatients = shift.MaxPatients
                };
            }

            return View(await BuildAdditionalPageAsync(form));
        }

        [HttpPost]
        public async Task<IActionResult> SaveAdditional([Bind(Prefix = "Form")] AdditionalShiftFormViewModel model)
        {
            if (ModelState.IsValid)
            {
                var input = new AdditionalShiftInputDto
                {
                    DoctorLocationId = model.ClinicId!.Value,
                    ShiftDate = model.Date!.Value,
                    StartTime = model.StartTime!.Value,
                    EndTime = model.EndTime!.Value,
                    MaxPatients = model.MaxPatients!.Value
                };

                var result = model.Id is null
                    ? await _extras.CreateAsync(DoctorId, input)
                    : await _extras.UpdateAsync(DoctorId, model.Id.Value, input);

                if (result.Succeeded)
                {
                    this.Flash(L[model.Id is null ? "The shift was added." : "The shift was updated."]);
                    return RedirectToAction(nameof(Additional));
                }
                ModelState.AddErrors(result, L);
            }

            return View(nameof(Additional), await BuildAdditionalPageAsync(model));
        }

        [HttpPost]
        public async Task<IActionResult> SetAdditionalActive(Guid id, bool isActive, string? cancellationReason)
        {
            var result = await _extras.SetActiveAsync(DoctorId, id, isActive, cancellationReason);
            this.FlashResult(result, isActive ? "The shift was activated." : "The shift was deactivated.", L);
            return RedirectToAction(nameof(Additional));
        }

        // ---------- Exceptions ----------

        [HttpGet]
        public async Task<IActionResult> Exceptions()
        {
            var form = new ShiftExceptionFormViewModel { ExceptionType = ShiftExceptionType.Blocked };
            return View(await BuildExceptionsPageAsync(form));
        }

        [HttpPost]
        public async Task<IActionResult> SaveException([Bind(Prefix = "Form")] ShiftExceptionFormViewModel model)
        {
            if (ModelState.IsValid)
            {
                var input = new ShiftExceptionInputDto
                {
                    ShiftId = model.ShiftId!.Value,
                    ExceptionDate = model.Date!.Value,
                    ExceptionType = model.ExceptionType!.Value,
                    StartTime = model.StartTime,
                    EndTime = model.EndTime,
                    Reason = model.Reason
                };

                var result = await _exceptions.CreateAsync(DoctorId, input);
                if (result.Succeeded)
                {
                    this.Flash(L["The exception was added."]);
                    return RedirectToAction(nameof(Exceptions));
                }
                ModelState.AddErrors(result, L);
            }

            return View(nameof(Exceptions), await BuildExceptionsPageAsync(model));
        }

        [HttpPost]
        public async Task<IActionResult> DeleteException(Guid id)
        {
            var result = await _exceptions.DeleteAsync(DoctorId, id);
            this.FlashResult(result, "The exception was deleted.", L);
            return RedirectToAction(nameof(Exceptions));
        }

        // ---------- Vacations ----------

        [HttpGet]
        public async Task<IActionResult> Vacations() =>
            View(await BuildVacationsPageAsync(new VacationFormViewModel()));

        [HttpPost]
        public async Task<IActionResult> SaveVacation([Bind(Prefix = "Form")] VacationFormViewModel model)
        {
            if (ModelState.IsValid)
            {
                var input = new VacationInputDto
                {
                    StartDate = model.StartDate!.Value,
                    EndDate = model.EndDate!.Value,
                    Reason = model.Reason
                };

                var result = await _vacations.CreateAsync(DoctorId, input);
                if (result.Succeeded)
                {
                    this.Flash(L["The vacation was added."]);
                    return RedirectToAction(nameof(Vacations));
                }
                ModelState.AddErrors(result, L);
            }

            return View(nameof(Vacations), await BuildVacationsPageAsync(model));
        }

        [HttpPost]
        public async Task<IActionResult> DeleteVacation(Guid id)
        {
            var result = await _vacations.DeleteAsync(DoctorId, id);
            this.FlashResult(result, "The vacation was deleted.", L);
            return RedirectToAction(nameof(Vacations));
        }

        private async Task<SchedulePageViewModel> BuildPageAsync(ShiftFormViewModel form, DateOnly? week = null) => new()
        {
            Week = await _week.GetWeekAsync(DoctorId, week),
            Items = await _shifts.GetAllAsync(DoctorId),
            Clinics = await _clinics.GetAllAsync(DoctorId),
            Exceptions = await _exceptions.GetAllAsync(DoctorId),
            Extras = (await _extras.GetAllAsync(DoctorId)).Where(s => s.IsActive).ToList(),
            Vacations = await _vacations.GetAllAsync(DoctorId),
            Form = form
        };

        private async Task<AdditionalShiftsPageViewModel> BuildAdditionalPageAsync(AdditionalShiftFormViewModel form) => new()
        {
            Items = await _extras.GetAllAsync(DoctorId),
            Clinics = await _clinics.GetAllAsync(DoctorId),
            Form = form
        };

        private async Task<ShiftExceptionsPageViewModel> BuildExceptionsPageAsync(ShiftExceptionFormViewModel form) => new()
        {
            Items = await _exceptions.GetAllAsync(DoctorId),
            Shifts = await _shifts.GetAllAsync(DoctorId),
            Form = form
        };

        private async Task<VacationsPageViewModel> BuildVacationsPageAsync(VacationFormViewModel form) => new()
        {
            Items = await _vacations.GetAllAsync(DoctorId),
            Form = form
        };
    }
}