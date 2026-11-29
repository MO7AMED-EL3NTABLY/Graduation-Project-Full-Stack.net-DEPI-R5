using MVC.BLL.DTOs;

namespace MVC.BLL.Interfaces;

public interface IReviewService
{
    Task<RateContextDto?> GetRateContextAsync(string patientId, string doctorId);
    Task<RateResultDto> SaveRatingAsync(string patientId, string doctorId, int rating);
    Task<RateResultDto> DeleteRatingAsync(string patientId, string doctorId);
}