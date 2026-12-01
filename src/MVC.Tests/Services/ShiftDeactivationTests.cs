using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using MVC.BLL.Common;
using MVC.BLL.Services;
using MVC.BLL.Services.Schedule;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Entities.Accounts;
using MVC.DAL.Entities.Booking;
using MVC.DAL.Entities.Locations;
using MVC.DAL.Entities.Notifications;
using MVC.DAL.Enums;

namespace MVC.Tests.Services
{
    // Deactivating a weekly shift (Schema: Shifts, Design Doc §7.5): coming appointments are cancelled by the system
    // (no canceller), their reminders cancelled and the patients notified; today's running occurrence keeps its own
    public class ShiftDeactivationTests
    {
        private const string DoctorId = "doctor-1";

        private static MediCareDbContext NewDb() =>
            new(new DbContextOptionsBuilder<MediCareDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                // The in-memory store has no transactions; ShiftService opens one, so it is ignored here
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options);

        private static (MediCareDbContext Db, Shift Shift) Seed()
        {
            var db = NewDb();
            // ShiftService loads the doctor's name for the notification, so the doctor must exist
            var user = new ApplicationUser { Id = DoctorId, FullName = "Test Doctor", IsActive = true };
            var doctor = new DoctorProfile { DoctorId = DoctorId, User = user, LicenseNumber = "L-1", University = "Cairo", Bio = "Bio" };
            var location = new Location { LocationId = Guid.NewGuid(), Name = "Clinic", Governorate = "Cairo", City = "Maadi", Address = "St 1" };
            var place = new DoctorLocation { DoctorLocationId = Guid.NewGuid(), DoctorId = DoctorId, Doctor = doctor, LocationId = location.LocationId, Location = location, VisitFee = 300, IsActive = true };
            // All day long, so "today" is always an occurrence in progress
            var shift = new Shift { ShiftId = Guid.NewGuid(), DoctorLocation = place, DoctorLocationId = place.DoctorLocationId,
                                    StartTime = new TimeOnly(0, 0), EndTime = new TimeOnly(23, 59), MaxPatients = 10, IsActive = true };
            db.AddRange(user, doctor, location, place, shift);
            db.SaveChanges();
            return (db, shift);
        }

        private static Appointment Book(MediCareDbContext db, Shift shift, DateOnly date, string patientId)
        {
            var a = new Appointment { AppointmentId = Guid.NewGuid(), PatientId = patientId, DoctorId = DoctorId, ShiftId = shift.ShiftId,
                                      AppointmentDate = date, VisitFee = 300, Status = AppointmentStatus.Confirmed, BookedAtUtc = DateTimeOffset.UtcNow };
            db.Appointments.Add(a);
            db.Reminders.Add(new Reminder { ReminderId = Guid.NewGuid(), AppointmentId = a.AppointmentId, DueAtUtc = DateTimeOffset.UtcNow.AddDays(1), Status = ReminderStatus.Pending });
            db.SaveChanges();
            return a;
        }

        private static ShiftService Service(MediCareDbContext db)
        {
            var notifications = new NotificationService(db);
            return new ShiftService(db, notifications, new ReminderService(db, notifications));
        }

        [Fact]
        public async Task Coming_appointments_are_cancelled_and_the_running_one_is_kept()
        {
            var (db, shift) = Seed();
            var today = DateOnly.FromDateTime(CairoTime.Now(DateTimeOffset.UtcNow));
            var running = Book(db, shift, today, "patient-today");
            var coming = Book(db, shift, today.AddDays(1), "patient-tomorrow");

            var result = await Service(db).SetActiveAsync(DoctorId, shift.ShiftId, isActive: false);

            Assert.True(result.Succeeded);
            Assert.False((await db.Shifts.SingleAsync()).IsActive);

            var kept = await db.Appointments.SingleAsync(a => a.AppointmentId == running.AppointmentId);
            Assert.Equal(AppointmentStatus.Confirmed, kept.Status);

            var cancelled = await db.Appointments.SingleAsync(a => a.AppointmentId == coming.AppointmentId);
            Assert.Equal(AppointmentStatus.Cancelled, cancelled.Status);
            Assert.Null(cancelled.CancelledByUserId); // A system cancellation: no user is recorded
            Assert.NotNull(cancelled.CancelledAtUtc);

            Assert.Equal(ReminderStatus.Cancelled, (await db.Reminders.SingleAsync(r => r.AppointmentId == coming.AppointmentId)).Status);
            Assert.Equal(ReminderStatus.Pending, (await db.Reminders.SingleAsync(r => r.AppointmentId == running.AppointmentId)).Status);

            var notification = await db.Notifications.SingleAsync();
            Assert.Equal("patient-tomorrow", notification.UserId);
            Assert.Equal(NotificationEventType.AppointmentCancelled, notification.EventType);
            Assert.Equal(coming.AppointmentId, notification.AppointmentId);
        }

        [Fact]
        public async Task Reactivating_never_restores_cancelled_appointments()
        {
            var (db, shift) = Seed();
            var coming = Book(db, shift, DateOnly.FromDateTime(CairoTime.Now(DateTimeOffset.UtcNow)).AddDays(2), "patient-1");
            var service = Service(db);

            await service.SetActiveAsync(DoctorId, shift.ShiftId, isActive: false);
            await service.SetActiveAsync(DoctorId, shift.ShiftId, isActive: true);

            Assert.True((await db.Shifts.SingleAsync()).IsActive);
            Assert.Equal(AppointmentStatus.Cancelled, (await db.Appointments.SingleAsync(a => a.AppointmentId == coming.AppointmentId)).Status);
        }
    }
}
