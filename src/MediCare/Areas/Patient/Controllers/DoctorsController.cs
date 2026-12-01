using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MVC.BLL.DTOs;
using MVC.BLL.DTOs.Booking;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
using MVC.PL.ViewModels.Booking;

namespace MVC.PL.Areas.Patient.Controllers;

[Area("Patient")]
[Authorize(Roles = AppRoles.Patient)]
public class DoctorsController : Controller
{
    private readonly IDoctorService _doctorService;

    public DoctorsController(IDoctorService doctorService)
    {
        _doctorService = doctorService;
    }

    // /Patient/Doctors
    public async Task<IActionResult> Index(string? search, Guid? specialtyId, int page = 1)
    {
        var result = await _doctorService.SearchAsync(new DoctorSearchFilterDto
        {
            Search = search,
            SpecialtyId = specialtyId,
            Page = page
        });

        var vm = new DoctorsIndexViewModel
        {
            Doctors = result,
            Specialties = await _doctorService.GetActiveSpecialtiesAsync(),
            Search = search,
            SpecialtyId = specialtyId
        };

        return View(vm);
    }

    // /Patient/Doctors/Details/{id}
    public async Task<IActionResult> Details(string id)
    {
        var doctor = await _doctorService.GetDetailsAsync(id);
        if (doctor is null) return NotFound();

        return View(doctor);
    }
}