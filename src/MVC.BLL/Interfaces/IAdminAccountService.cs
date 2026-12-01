using MVC.BLL.Common;
using MVC.BLL.DTOs.Accounts;

namespace MVC.BLL.Interfaces
{
    // Admin management of user accounts
    public interface IAdminAccountService
    {
        Task<List<AccountListItemDto>> GetAllAsync();

        // reason: optional, typed by the person who suspends; stored on the cancelled appointments (empty -> NULL)
        Task<ServiceResult> SetActiveAsync(string userId, bool isActive, string currentAdminId, string? reason = null);

        Task<ServiceResult> CreateAdminAsync(CreateAdminDto dto);
    }
}