using Microsoft.Extensions.DependencyInjection;
using MVC.BLL.Interfaces;
using MVC.BLL.Services.Accounts;
using MVC.BLL.Services.Clinics;
using MVC.BLL.Services.Schedule;
using MVC.BLL.Services.Specialties;

namespace MVC.BLL
{
    // Registers the Module 2 services in DI - one line in Program.cs
    public static class ClinicsModuleExtensions
    {
        public static IServiceCollection AddClinicsModule(this IServiceCollection services)
        {
            services.AddScoped<ISpecialtyService, SpecialtyService>();
            services.AddScoped<IClinicService, ClinicService>();
            services.AddScoped<IShiftService, ShiftService>();
            services.AddScoped<IAdditionalShiftService, AdditionalShiftService>();
            services.AddScoped<IShiftExceptionService, ShiftExceptionService>();
            services.AddScoped<IVacationService, VacationService>();
            services.AddScoped<IScheduleWeekService, ScheduleWeekService>(); // D06 "This week"
            services.AddScoped<IAdminAccountService, AdminAccountService>();
            return services;
        }
    }
}