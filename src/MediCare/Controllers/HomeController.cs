using Microsoft.AspNetCore.Mvc;
using MVC.BLL.DTOs.AI;
using MVC.BLL.Interfaces;
using MVC.PL.Models;
using System.Diagnostics;

namespace MVC.PL.Controllers
{
    public class HomeController : Controller
    {
        private readonly ILogger<HomeController> _logger;

        public HomeController(ILogger<HomeController> logger)
        {
            _logger = logger;
        }

        public IActionResult Index()
        {
            return View();
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error(int? statusCode = null)
        {
            var code = statusCode ?? HttpContext.Response.StatusCode;
            if (code < 400) code = 500;
            ViewData["StatusCode"] = code;
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }

        [HttpGet]
        public async Task<IActionResult> TestGroq(
            [FromServices] IGroqAIService groqAIService)
        {
            var messages = new List<GroqMessageDto>
            {
                new()
                {
                     Role = "user",
                     Content = "Reply with exactly: MediCare AI is connected."
                }
            };

            var result = await groqAIService.GetChatCompletionAsync(messages);

            return Content(result);
        }

        [HttpGet]
        public async Task<IActionResult> TestMedicineAI(
            [FromServices] IMedicineAIService medicineAIService)
        {
            var request = new MedicineAIRequestDto
            {
                MedicineName = "Paracetamol",
                Question = "Can it cause liver problems?"
            };

            var result = await medicineAIService.ExplainMedicineAsync(request);

            return Json(result);
        }
    }
}