using MVC.BLL.DTOs;

namespace MVC.BLL.Interfaces;

public interface IRescheduleService
{
    Task<RescheduleContextDto?> GetContextAsync(Guid appointmentId, string patientId);
    Task<HoldResultDto> CreateHoldAsync(string patientId, Guid appointmentId, Guid shiftId, DateOnly date);
    Task<RescheduleSummaryDto?> GetSummaryAsync(Guid holdId, string patientId);
    Task<ConfirmResultDto> ConfirmAsync(Guid holdId, string patientId);
}