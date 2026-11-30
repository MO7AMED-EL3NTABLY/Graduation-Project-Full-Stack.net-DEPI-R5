using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MVC.BLL.Common;
using MVC.BLL.DTOs.Accounts;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Entities.Accounts;

namespace MVC.BLL.Services.Accounts
{
    // Admin management of user accounts: list, activate/deactivate, create admin
    public class AdminAccountService : IAdminAccountService
    {
        private readonly MediCareDbContext _db;
        private readonly UserManager<ApplicationUser> _userManager;

        public AdminAccountService(MediCareDbContext db, UserManager<ApplicationUser> userManager)
        {
            _db = db;
            _userManager = userManager;
        }

        public async Task<List<AccountListItemDto>> GetAllAsync()
        {
            // Each account has exactly one role
            var query =
                from user in _db.Users
                join userRole in _db.UserRoles on user.Id equals userRole.UserId
                join role in _db.Roles on userRole.RoleId equals role.Id
                orderby user.FullName
                select new AccountListItemDto
                {
                    UserId = user.Id,
                    FullName = user.FullName,
                    Email = user.Email ?? string.Empty,
                    PhoneNumber = user.PhoneNumber,
                    Role = role.Name!,
                    IsActive = user.IsActive
                };

            return await query.ToListAsync();
        }

        public async Task<ServiceResult> SetActiveAsync(string userId, bool isActive, string currentAdminId)
        {
            if (userId == currentAdminId && !isActive)
                return ServiceResult.Fail("You can't deactivate your own account.");

            var user = await _userManager.FindByIdAsync(userId);
            if (user is null)
                return ServiceResult.Fail("Account not found.");

            user.IsActive = isActive;

            // Saves the user with a new security stamp, so open sessions get signed out
            var result = await _userManager.UpdateSecurityStampAsync(user);
            if (!result.Succeeded)
                return ServiceResult.Fail(result.Errors.Select(e => e.Description));

            return ServiceResult.Success();
        }

        public async Task<ServiceResult> CreateAdminAsync(CreateAdminDto dto)
        {
            var email = dto.Email.Trim();
            if (await _userManager.FindByEmailAsync(email) is not null)
                return ServiceResult.Fail("An account with this email already exists.");

            // The account and its role are saved together, or nothing is saved
            await using var transaction = await _db.Database.BeginTransactionAsync();

            var admin = new ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FullName = dto.FullName.Trim(),
                IsActive = true
            };

            var create = await _userManager.CreateAsync(admin, dto.Password);
            if (!create.Succeeded)
                return ServiceResult.Fail(create.Errors.Select(e => e.Description));

            var addRole = await _userManager.AddToRoleAsync(admin, AppRoles.Admin);
            if (!addRole.Succeeded)
                return ServiceResult.Fail(addRole.Errors.Select(e => e.Description));

            await transaction.CommitAsync();
            return ServiceResult.Success();
        }
    }
}