using Microsoft.Extensions.DependencyInjection;
using MVC.BLL.Interfaces;
using MVC.BLL.Services.Booking;

namespace MVC.BLL
{
    // Registers the Module 3 services (doctor discovery, booking, holds, appointments, queue,
    // rescheduling, reviews) in DI - one line in Program.cs
    public static class BookingModuleExtensions
    {
        public static IServiceCollection AddBookingModule(this IServiceCollection services)
        {
            services.AddScoped<IDoctorService, DoctorService>();
            services.AddScoped<IBookingService, BookingService>();
            services.AddScoped<IHoldService, HoldService>();
            services.AddScoped<IAppointmentService, AppointmentService>();
            services.AddScoped<IMyAppointmentsService, MyAppointmentsService>();
            services.AddScoped<IDoctorQueueService, DoctorQueueService>();
            services.AddScoped<IRescheduleService, RescheduleService>();
            services.AddScoped<IAdminAppointmentService, AdminAppointmentService>();
            services.AddScoped<IReviewService, ReviewService>();
            services.AddScoped<IAppointmentMaintenanceService, AppointmentMaintenanceService>();
            return services;
        }
    }
}
