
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
    public class ReportExplanationController : Controller
    {
        private const long MaxFileSize = 10 * 1024 * 1024;

        private readonly IReportExplanationService _reportExplanationService;

        public ReportExplanationController(
            IReportExplanationService reportExplanationService)
        {
            _reportExplanationService = reportExplanationService;
        }

        [HttpGet]
        public IActionResult Index()
        {
            return View(new ReportExplanationViewModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Index(ReportExplanationViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            var file = model.File!;

            if (file.Length == 0)
            {
                ModelState.AddModelError(nameof(model.File), "The uploaded file is empty.");
                return View(model);
            }

            if (file.Length > MaxFileSize)
            {
                ModelState.AddModelError(nameof(model.File), "Maximum file size is 10 MB.");
                return View(model);
            }

            if (Path.GetExtension(file.FileName).ToLowerInvariant() != ".pdf")
            {
                ModelState.AddModelError(nameof(model.File), "Only PDF files are allowed.");
                return View(model);
            }

            // Verify PDF file signature
            await using (var checkStream = file.OpenReadStream())
            {
                var header = new byte[5];
                var bytesRead = await checkStream.ReadAsync(header);

                if (bytesRead != 5 ||
                    System.Text.Encoding.ASCII.GetString(header) != "%PDF-")
                {
                    ModelState.AddModelError(
                        nameof(model.File),
                        "Invalid PDF file.");

                    return View(model);
                }
            }

            try
            {
                await using var stream = file.OpenReadStream();

                var extractedText = _reportExplanationService.ExtractTextFromPdf(stream);

                var response = await _reportExplanationService.ExplainReportAsync(
                    new ReportExplanationRequestDto
                    {
                        ExtractedText = extractedText
                    });

                model.Summary = response.Summary;
                model.KeyFindings = response.KeyFindings;
                model.MedicalExplanation = response.MedicalExplanation;
                model.Disclaimer = response.Disclaimer;
            }
            catch (InvalidOperationException ex)
            {
                ModelState.AddModelError(nameof(model.File), ex.Message);
            }
            catch (Exception)
            {
                ModelState.AddModelError(
                    "",
                    "Unable to process the report. Please try again.");
            }

            return View(model);
        }
    }
}
