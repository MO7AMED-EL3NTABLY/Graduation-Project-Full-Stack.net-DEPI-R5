using Microsoft.Extensions.DependencyInjection;
using MVC.BLL.Interfaces;
using MVC.BLL.Services.Prescriptions;

namespace MVC.BLL
{
    // Registers the Module 4 (Prescriptions & Medical Profile) services in DI - one line in Program.cs
    public static class PrescriptionsModuleExtensions
    {
        public static IServiceCollection AddPrescriptionsModule(this IServiceCollection services)
        {
            services.AddScoped<IPrescriptionService, PrescriptionService>();
            services.AddScoped<IVisitService, VisitService>();
            services.AddScoped<IPatientPrescriptionService, PatientPrescriptionService>();
            services.AddScoped<IMedicationService, MedicationService>();
            services.AddScoped<IMedicalProfileService, MedicalProfileService>();
            services.AddScoped<IMedicalFileAccessService, MedicalFileAccessService>();
            services.AddScoped<IPrescriptionLifecycleService, PrescriptionLifecycleService>();

            return services;
        }
    }
}
