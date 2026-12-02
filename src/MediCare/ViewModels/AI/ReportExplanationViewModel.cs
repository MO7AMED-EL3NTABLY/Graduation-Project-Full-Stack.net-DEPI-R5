using Microsoft.AspNetCore.Http;
using System.ComponentModel.DataAnnotations;

namespace MVC.PL.ViewModels.AI
{
    public class ReportExplanationViewModel
    {
        [Required(ErrorMessage = "Please upload a PDF report.")]
        public IFormFile? File { get; set; }

        public string? Summary { get; set; }
        public string? KeyFindings { get; set; }
        public string? MedicalExplanation { get; set; }
        public string? Disclaimer { get; set; }
    }
}