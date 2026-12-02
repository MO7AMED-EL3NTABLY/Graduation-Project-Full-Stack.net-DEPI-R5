using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MVC.BLL.DTOs.AI
{
    public class ReportExplanationResponseDto
    {
        public string Summary { get; set; } = string.Empty;
        public string KeyFindings { get; set; } = string.Empty;
        public string MedicalExplanation { get; set; } = string.Empty;
        public string Disclaimer { get; set; } = string.Empty;
    }
}
