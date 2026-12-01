using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
using MVC.PL.ViewModels.Booking;

using Microsoft.Extensions.Localization;
using MVC.PL.Security;
namespace MVC.PL.Areas.Patient.Controllers;

[Area("Patient")]
[Authorize(Roles = AppRoles.Patient)]
public class AppointmentsController : Controller
{
    private readonly IDoctorService _doctorService;
    private readonly IBookingService _bookingService;
    private readonly IHoldService _holdService;
    private readonly IAppointmentService _appointmentService;
    private readonly IStringLocalizer<SharedResource> L;

    public AppointmentsController(
        IDoctorService doctorService,
        IBookingService bookingService,
        IHoldService holdService,
        IAppointmentService appointmentService,
        IStringLocalizer<SharedResource> localizer)
    {
        _doctorService = doctorService;
        _bookingService = bookingService;
        _holdService = holdService;
        _appointmentService = appointmentService;
        L = localizer;
    }

    // /Patient/Appointments/Book?doctorId=...&locationId=...
    public async Task<IActionResult> Book(string doctorId, Guid? locationId)
    {
        var doctor = await _doctorService.GetDetailsAsync(doctorId);
        if (doctor is null) return NotFound();

        var location = doctor.Locations.FirstOrDefault(l => l.DoctorLocationId == locationId)
                       ?? doctor.Locations.FirstOrDefault();

        var vm = new BookViewModel { Doctor = doctor, SelectedLocation = location };

        if (location is not null)
            vm.Days = await _bookingService.GetAvailabilityAsync(location.DoctorLocationId);

        return View(vm);
    }

    // The patient picked a shift (weekly, or extra when isAdditional): hold a seat for 2 minutes
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Hold(string doctorId, Guid locationId, Guid shiftId, DateOnly date, bool isAdditional = false)
    {
        var patientId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (patientId is null) return Challenge();

        var result = await _holdService.CreateHoldAsync(patientId, shiftId, date, isAdditional);

        if (!result.Success)
        {
            this.Flash(L[result.Error!], success: false);
            return RedirectToAction(nameof(Book), new { doctorId, locationId });
        }

        return RedirectToAction(nameof(Summary), new { holdId = result.HoldId });
    }

    // Appointment summary with the countdown
    public async Task<IActionResult> Summary(Guid holdId)
    {
        var patientId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (patientId is null) return Challenge();

        var summary = await _holdService.GetHoldSummaryAsync(holdId, patientId);
        if (summary is null) return View("Expired");

        return View(summary);
    }

    // Confirm the booking: the hold becomes a real appointment
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Confirm(Guid holdId)
    {
        var patientId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (patientId is null) return Challenge();

        var result = await _appointmentService.ConfirmHoldAsync(holdId, patientId);

        if (!result.Success)
        {
            this.Flash(L[result.Error!], success: false);
            return RedirectToAction(nameof(Summary), new { holdId });
        }

        return RedirectToAction(nameof(Confirmed), new { id = result.AppointmentId });
    }

    // "Your appointment is booked"
    public async Task<IActionResult> Confirmed(Guid id)
    {
        var patientId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (patientId is null) return Challenge();

        var confirmation = await _appointmentService.GetConfirmationAsync(id, patientId);
        if (confirmation is null) return NotFound();

        return View(confirmation);
    }

    // /Patient/Appointments?tab=upcoming|past
    public async Task<IActionResult> Index([FromServices] IMyAppointmentsService myAppointments, string tab = "upcoming")
    {
        var patientId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (patientId is null) return Challenge();

        var isUpcoming = !string.Equals(tab, "past", StringComparison.OrdinalIgnoreCase);
        ViewData["Tab"] = isUpcoming ? "upcoming" : "past";

        var list = await myAppointments.GetMyAppointmentsAsync(patientId, isUpcoming);
        return View(list);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel([FromServices] IMyAppointmentsService myAppointments, Guid id)
    {
        var patientId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (patientId is null) return Challenge();

        var result = await myAppointments.CancelAsync(id, patientId);

        if (result.Success)
            this.Flash(L["Your appointment was cancelled."]);
        else
            this.Flash(L[result.Error!], success: false);

        return RedirectToAction(nameof(Index));
    }

    // ---------- Change an appointment (Reschedule) ----------

    // /Patient/Appointments/Reschedule/{id}?locationId=...
    public async Task<IActionResult> Reschedule([FromServices] IRescheduleService reschedule, Guid id, Guid? locationId)
    {
        var patientId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (patientId is null) return Challenge();

        var current = await reschedule.GetContextAsync(id, patientId);
        if (current is null) return NotFound();

        if (!current.CanReschedule)
        {
            this.Flash(L["Changing the appointment is only possible before the shift starts."], success: false);
            return RedirectToAction(nameof(Index));
        }

        var doctor = await _doctorService.GetDetailsAsync(current.DoctorId);
        if (doctor is null) return NotFound();

        var location = doctor.Locations.FirstOrDefault(l => l.DoctorLocationId == locationId)
                       ?? doctor.Locations.FirstOrDefault(l => l.DoctorLocationId == current.DoctorLocationId)
                       ?? doctor.Locations.FirstOrDefault();

        var vm = new RescheduleViewModel { Current = current, Doctor = doctor, SelectedLocation = location };

        if (location is not null)
            vm.Days = await _bookingService.GetAvailabilityAsync(location.DoctorLocationId);

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RescheduleHold(
        [FromServices] IRescheduleService reschedule, Guid id, Guid locationId, Guid shiftId, DateOnly date, bool isAdditional = false)
    {
        var patientId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (patientId is null) return Challenge();

        var result = await reschedule.CreateHoldAsync(patientId, id, shiftId, date, isAdditional);

        if (!result.Success)
        {
            this.Flash(L[result.Error!], success: false);
            return RedirectToAction(nameof(Reschedule), new { id, locationId });
        }

        return RedirectToAction(nameof(RescheduleSummary), new { holdId = result.HoldId });
    }

    public async Task<IActionResult> RescheduleSummary([FromServices] IRescheduleService reschedule, Guid holdId)
    {
        var patientId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (patientId is null) return Challenge();

        var summary = await reschedule.GetSummaryAsync(holdId, patientId);
        if (summary is null) return View("Expired");

        return View(summary);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmReschedule([FromServices] IRescheduleService reschedule, Guid holdId)
    {
        var patientId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (patientId is null) return Challenge();

        var result = await reschedule.ConfirmAsync(holdId, patientId);

        if (!result.Success)
        {
            this.Flash(L[result.Error!], success: false);
            return RedirectToAction(nameof(RescheduleSummary), new { holdId });
        }

        return RedirectToAction(nameof(Confirmed), new { id = result.AppointmentId });
    }
}