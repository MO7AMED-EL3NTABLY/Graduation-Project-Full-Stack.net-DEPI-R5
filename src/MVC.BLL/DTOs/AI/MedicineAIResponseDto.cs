using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MVC.BLL.DTOs.AI
{
    public class MedicineAIResponseDto
    {
        public string Overview { get; set; } = string.Empty;
        public string SideEffects { get; set; } = string.Empty;
        public string Warnings { get; set; } = string.Empty;
        public string Answer { get; set; } = string.Empty;
        public string Disclaimer { get; set; } = string.Empty;
    }
}
