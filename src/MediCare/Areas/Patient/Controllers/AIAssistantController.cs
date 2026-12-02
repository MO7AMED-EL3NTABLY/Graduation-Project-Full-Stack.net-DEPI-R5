
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MVC.BLL.DTOs.AI;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
using MVC.PL.ViewModels.AI;

namespace MVC.PL.Areas.Patient.Controllers
{
    [Area("Patient")]
    [Authorize(Roles = AppRoles.Patient)]
    public class AIAssistantController : Controller
    {
        private readonly IMedicineAIService _medicineAI;
        private readonly IPatientPrescriptionService _prescriptions;

        public AIAssistantController(
            IMedicineAIService medicineAI,
            IPatientPrescriptionService prescriptions)
        {
            _medicineAI = medicineAI;
            _prescriptions = prescriptions;
        }

        [HttpGet]
        public async Task<IActionResult> Index(Guid prescriptionMedicineId)
        {
            var patientId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrEmpty(patientId))
                return Challenge();

            var medicineName = await _prescriptions.GetMedicineNameForAIAsync(
                patientId,
                prescriptionMedicineId);

            if (medicineName is null)
                return NotFound();

            return View(new AIAssistantViewModel
            {
                PrescriptionMedicineId = prescriptionMedicineId,
                MedicineName = medicineName
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Index(AIAssistantViewModel model)
        {
            var patientId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrEmpty(patientId))
                return Challenge();

            // Validate the selected medicine ID.
            if (model.PrescriptionMedicineId == Guid.Empty)
                return NotFound();

            // Get the medicine name from the patient's own prescription.
            var medicineName = await _prescriptions.GetMedicineNameForAIAsync(
                patientId,
                model.PrescriptionMedicineId);

            if (medicineName is null)
                return NotFound();

            // Never trust the medicine name sent from the browser.
            model.MedicineName = medicineName;

            // Validate the question.
            if (string.IsNullOrWhiteSpace(model.Question))
            {
                ModelState.AddModelError(
                    nameof(model.Question),
                    "Please enter your question.");

                return View(model);
            }

            try
            {
                var response = await _medicineAI.ExplainMedicineAsync(
                    new MedicineAIRequestDto
                    {
                        MedicineName = medicineName,
                        Question = model.Question
                    });

                model.Overview = response.Overview;
                model.SideEffects = response.SideEffects;
                model.Warnings = response.Warnings;
                model.Answer = response.Answer;
                model.Disclaimer = response.Disclaimer;
            }
            catch (Exception)
            {
                ModelState.AddModelError(
                    "",
                    "Unable to get an AI response. Please try again.");
            }

            return View(model);
        }
    }
}
