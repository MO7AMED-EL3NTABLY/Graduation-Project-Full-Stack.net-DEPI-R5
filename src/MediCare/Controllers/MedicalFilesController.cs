using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
using MVC.DAL.Entities.Accounts;

namespace MVC.PL.Controllers
{
    // Module 4 - medical documents and scan results. No direct link: every request is authorized (D-04 #8)
    [Authorize(Roles = AppRoles.Patient + "," + AppRoles.Doctor)]
    public class MedicalFilesController : Controller
    {
        private readonly IMedicalFileAccessService _files;
        private readonly UserManager<ApplicationUser> _users;

        public MedicalFilesController(IMedicalFileAccessService files, UserManager<ApplicationUser> users)
        {
            _files = files;
            _users = users;
        }

        [HttpGet("/files/medical/{id:guid}")]
        public async Task<IActionResult> Document(Guid id, bool download = false)
        {
            var file = await _files.GetAsync(_users.GetUserId(User)!, User.IsInRole(AppRoles.Doctor), id);
            if (file is null)
                return NotFound();

            Response.Headers["X-Content-Type-Options"] = "nosniff";
            Response.Headers["Cache-Control"] = "private, no-store";
            return download
                ? File(file.Content, file.ContentType, file.FileName)
                : File(file.Content, file.ContentType);
        }
    }
}
