global using CairoTime = MVC.BLL.Common.CairoTime;

namespace MVC.BLL.Common
{
    // Converts between UTC and Cairo time
    // Instants are stored in UTC; appointment dates and medicine times are Cairo time
    public static class CairoTime
    {
        public static readonly TimeZoneInfo Zone = FindZone();

        // Current Cairo date and time (from a given UTC instant)
        public static DateTime Now(DateTimeOffset utcNow) => TimeZoneInfo.ConvertTime(utcNow, Zone).DateTime;

        // Current Cairo date and time (with offset, used by Booking module)
        public static DateTimeOffset Now() => TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Zone);

        // UTC instant -> Cairo date and time (for showing times in the pages, whatever the server's time zone is)
        public static DateTime ToCairo(DateTimeOffset utc) => TimeZoneInfo.ConvertTime(utc, Zone).DateTime;

        // Cairo local date and time as an exact moment with Cairo offset (used by Booking module)
        public static DateTimeOffset At(DateOnly date, TimeOnly time)
        {
            var local = date.ToDateTime(time);
            return new DateTimeOffset(local, Zone.GetUtcOffset(local));
        }

        // Cairo date + Cairo time -> UTC instant
        public static DateTimeOffset ToUtc(DateOnly date, TimeOnly time)
        {
            var local = date.ToDateTime(time, DateTimeKind.Unspecified);

            // Clock moved forward (summer time): this local time doesn't exist, so use the hour after it
            if (Zone.IsInvalidTime(local))
                local = local.AddHours(1);

            return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, Zone), TimeSpan.Zero);
        }

        private static TimeZoneInfo FindZone()
        {
            // IANA id (Linux / Windows with ICU), then the Windows id
            if (TimeZoneInfo.TryFindSystemTimeZoneById("Africa/Cairo", out var zone))
                return zone;
            return TimeZoneInfo.FindSystemTimeZoneById("Egypt Standard Time");
        }
    }
}