using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
using MVC.DAL.Entities.Accounts;
using MVC.PL.Security;

namespace MVC.PL.Areas.Doctor.Controllers
{
    // Module 4 - Visit page (Figma D03): the appointment and the patient's record
    // Opened from the shift queue: /Doctor/Visits/Details/{appointmentId}
    [Area("Doctor")]
    [Authorize(Roles = AppRoles.Doctor)]
    public class VisitsController : Controller
    {
        private readonly IVisitService _visits;
        private readonly UserManager<ApplicationUser> _users;
        private readonly IStringLocalizer<SharedResource> L;

        public VisitsController(IVisitService visits, UserManager<ApplicationUser> users, IStringLocalizer<SharedResource> localizer)
        {
            _visits = visits;
            _users = users;
            L = localizer;
        }

        [HttpGet]
        public async Task<IActionResult> Details(Guid id)
        {
            var visit = await _visits.GetAsync(_users.GetUserId(User)!, id);
            if (visit is null)
            {
                this.Flash(L["Appointment not found."], success: false);
                return RedirectToAction("Index", "Home", new { area = "Doctor" });
            }
            return View(visit);
        }

        // /Doctor/Visits/Prescription/{id}?appointmentId=... (the visit to go back to)
        [HttpGet]
        public async Task<IActionResult> Prescription(Guid id, Guid appointmentId)
        {
            var prescription = await _visits.GetPrescriptionAsync(_users.GetUserId(User)!, id);
            if (prescription is null)
            {
                this.Flash(L["Prescription not found."], success: false);
                return RedirectToAction(nameof(Details), new { id = appointmentId });
            }
            ViewData["AppointmentId"] = appointmentId;
            return View(prescription);
        }
    }
}
