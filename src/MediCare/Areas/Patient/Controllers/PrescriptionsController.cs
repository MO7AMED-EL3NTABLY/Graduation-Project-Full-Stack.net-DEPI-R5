using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
using MVC.DAL.Entities.Accounts;

namespace MVC.PL.Areas.Patient.Controllers
{
    // Module 4 - the patient's prescriptions (Figma P07) - read only
    // /Patient/Prescriptions?id=...&tab=finished
    [Area("Patient")]
    [Authorize(Roles = AppRoles.Patient)]
    public class PrescriptionsController : Controller
    {
        private readonly IPatientPrescriptionService _prescriptions;
        private readonly UserManager<ApplicationUser> _users;

        public PrescriptionsController(IPatientPrescriptionService prescriptions, UserManager<ApplicationUser> users)
        {
            _prescriptions = prescriptions;
            _users = users;
        }

        [HttpGet]
        public async Task<IActionResult> Index(Guid? id, string? tab)
        {
            var page = await _prescriptions.GetPageAsync(_users.GetUserId(User)!, id);

            // Open the tab that holds the selected prescription unless one was asked for
            var finished = tab == "finished"
                || (tab is null && page.Selected is not null && page.Finished.Any(r => r.PrescriptionId == page.Selected.PrescriptionId));
            ViewData["Tab"] = finished ? "finished" : "active";
            return View(page);
        }
    }
}
