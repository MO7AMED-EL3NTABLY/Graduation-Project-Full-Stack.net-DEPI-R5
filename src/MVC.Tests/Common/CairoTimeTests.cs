using MVC.BLL.Common;

namespace MVC.Tests.Common
{
    // Instants are UTC; appointment dates and medicine times are Cairo time
    public class CairoTimeTests
    {
        [Fact]
        public void Winter_time_is_UTC_plus_2()
        {
            var utc = CairoTime.ToUtc(new DateOnly(2026, 1, 15), new TimeOnly(9, 0));
            Assert.Equal(new DateTimeOffset(2026, 1, 15, 7, 0, 0, TimeSpan.Zero), utc);
        }

        [Fact]
        public void ToUtc_and_ToCairo_round_trip()
        {
            var date = new DateOnly(2026, 11, 30);
            var time = new TimeOnly(20, 30);
            var back = CairoTime.ToCairo(CairoTime.ToUtc(date, time));
            Assert.Equal(date.ToDateTime(time), back);
        }

        [Fact]
        public void ToUtc_always_returns_offset_zero()
        {
            Assert.Equal(TimeSpan.Zero, CairoTime.ToUtc(new DateOnly(2026, 7, 1), new TimeOnly(12, 0)).Offset);
        }
    }
}
