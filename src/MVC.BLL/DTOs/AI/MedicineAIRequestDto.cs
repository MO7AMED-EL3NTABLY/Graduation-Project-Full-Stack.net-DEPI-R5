using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MVC.BLL.DTOs.AI
{
    public class MedicineAIRequestDto
    {
        [Required]
        [StringLength(100)]
        public string MedicineName { get; set; } = string.Empty;
        public string? Question { get; set; }

    }
}
