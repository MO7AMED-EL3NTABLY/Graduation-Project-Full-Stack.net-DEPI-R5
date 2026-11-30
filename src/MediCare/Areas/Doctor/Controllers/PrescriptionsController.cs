using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
using MVC.DAL.Entities.Accounts;
using MVC.PL.Security;
using MVC.PL.ViewModels.Prescriptions;

namespace MVC.PL.Areas.Doctor.Controllers
{
    // Module 4 - prescriptions the doctor writes during a visit
    // Opened from the shift queue: /Doctor/Prescriptions/Create?appointmentId=...
    [Area("Doctor")]
    [Authorize(Roles = AppRoles.Doctor)]
    [AutoValidateAntiforgeryToken]
    public class PrescriptionsController : Controller
    {
        private readonly IPrescriptionService _prescriptions;
        private readonly UserManager<ApplicationUser> _users;
        private readonly IStringLocalizer<SharedResource> L;

        public PrescriptionsController(
            IPrescriptionService prescriptions,
            UserManager<ApplicationUser> users,
            IStringLocalizer<SharedResource> localizer)
        {
            _prescriptions = prescriptions;
            _users = users;
            L = localizer;
        }

        private string DoctorId => _users.GetUserId(User)!;

        [HttpGet]
        public async Task<IActionResult> Create(Guid appointmentId)
        {
            var form = await _prescriptions.GetCreateFormAsync(DoctorId, appointmentId);
            if (form is null)
                return NotOpen(appointmentId);

            return View(new CreatePrescriptionViewModel { AppointmentId = appointmentId, Form = form });
        }

        [HttpPost]
        public async Task<IActionResult> Create(CreatePrescriptionViewModel model)
        {
            if (ModelState.IsValid)
            {
                var result = await _prescriptions.CreateAsync(DoctorId, model.ToDto());
                if (result.Succeeded)
                {
                    this.Flash(L["The prescription was saved and the visit is completed."]);
                    return RedirectToAction("Details", "Visits", new { area = "Doctor", id = model.AppointmentId });
                }
                ModelState.AddErrors(result, L);
            }

            // Show the form again with the doctor's input
            var form = await _prescriptions.GetCreateFormAsync(DoctorId, model.AppointmentId);
            if (form is null)
                return NotOpen(model.AppointmentId);

            model.Form = form;
            return View(model);
        }

        // ================= Renew =================

        [HttpGet]
        public async Task<IActionResult> Renew(Guid appointmentId, Guid prescriptionId)
        {
            var form = await _prescriptions.GetRenewFormAsync(DoctorId, appointmentId, prescriptionId);
            if (form is null)
                return NotOpen(appointmentId);

            return View(RenewPrescriptionViewModel.From(form));
        }

        [HttpPost]
        public async Task<IActionResult> Renew(RenewPrescriptionViewModel model)
        {
            if (ModelState.IsValid)
            {
                var result = await _prescriptions.RenewAsync(DoctorId, model.ToDto());
                if (result.Succeeded)
                {
                    this.Flash(L["The prescription was renewed."]);
                    return RedirectToAction("Details", "Visits", new { area = "Doctor", id = model.AppointmentId });
                }
                ModelState.AddErrors(result, L);
            }

            var form = await _prescriptions.GetRenewFormAsync(DoctorId, model.AppointmentId, model.PrescriptionId);
            if (form is null)
                return NotOpen(model.AppointmentId);

            model.Form = form;
            return View(model);
        }

        // ================= Finish (confirmed in a dialog on the visit page) =================

        [HttpPost]
        public async Task<IActionResult> Finish(Guid appointmentId, Guid prescriptionId)
        {
            var result = await _prescriptions.FinishAsync(DoctorId, appointmentId, prescriptionId);
            this.FlashResult(result, "The prescription was finished.", L);
            return RedirectToAction("Details", "Visits", new { area = "Doctor", id = appointmentId });
        }

        // ================= Scan order (dialog on the visit page) =================

        [HttpPost]
        public async Task<IActionResult> AddScanOrder(AddScanOrderViewModel model)
        {
            var result = await _prescriptions.AddScanOrderAsync(DoctorId, model.ToAddDto());
            this.FlashResult(result, "The scan order was sent to the patient.", L);
            return RedirectToAction("Details", "Visits", new { area = "Doctor", id = model.AppointmentId });
        }

        // ================= Delete (NonChronic, confirmed on the prescription page) =================

        [HttpPost]
        public async Task<IActionResult> Delete(Guid prescriptionId, Guid appointmentId)
        {
            var result = await _prescriptions.DeleteAsync(DoctorId, prescriptionId);
            this.FlashResult(result, "The prescription was deleted.", L);
            return result.Succeeded
                ? RedirectToAction("Details", "Visits", new { area = "Doctor", id = appointmentId })
                : RedirectToAction("Prescription", "Visits", new { area = "Doctor", id = prescriptionId, appointmentId });
        }

        // ================= Chronic conditions (visit page) =================

        [HttpPost]
        public async Task<IActionResult> RenameCondition(Guid conditionId, string name, Guid appointmentId)
        {
            var result = await _prescriptions.RenameConditionAsync(DoctorId, conditionId, name ?? string.Empty);
            this.FlashResult(result, "The condition was updated.", L);
            return RedirectToAction("Details", "Visits", new { area = "Doctor", id = appointmentId });
        }

        [HttpPost]
        public async Task<IActionResult> DeleteCondition(Guid conditionId, Guid appointmentId)
        {
            var result = await _prescriptions.DeleteConditionAsync(DoctorId, conditionId);
            this.FlashResult(result, "The condition was deleted.", L);
            return RedirectToAction("Details", "Visits", new { area = "Doctor", id = appointmentId });
        }

        // Prescription page: Chronic -> NonChronic
        [HttpPost]
        public async Task<IActionResult> MakeNonChronic(Guid prescriptionId, Guid appointmentId)
        {
            var result = await _prescriptions.MakeNonChronicAsync(DoctorId, prescriptionId);
            this.FlashResult(result, "The prescription is now non-chronic.", L);
            return RedirectToAction("Prescription", "Visits", new { area = "Doctor", id = prescriptionId, appointmentId });
        }

        // Not this doctor's visit today -> back to the visit page
        private IActionResult NotOpen(Guid appointmentId)
        {
            this.Flash(L["This appointment is not open for a prescription."], success: false);
            return RedirectToAction("Details", "Visits", new { area = "Doctor", id = appointmentId });
        }
    }
}
