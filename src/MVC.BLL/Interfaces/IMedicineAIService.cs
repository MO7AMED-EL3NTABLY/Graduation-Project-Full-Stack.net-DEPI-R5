using MVC.BLL.DTOs.AI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MVC.BLL.Interfaces
{
    public interface IMedicineAIService
    {
        Task<MedicineAIResponseDto> ExplainMedicineAsync(
            MedicineAIRequestDto request,
            CancellationToken cancellationToken = default);
    }
}
