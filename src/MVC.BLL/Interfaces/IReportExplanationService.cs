using MVC.BLL.DTOs.AI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MVC.BLL.Interfaces
{
    public interface IReportExplanationService
    {
        string ExtractTextFromPdf(Stream pdfStream);

        Task<ReportExplanationResponseDto> ExplainReportAsync(
            ReportExplanationRequestDto request,
            CancellationToken cancellationToken = default);
    }
}
