using MVC.BLL.Common;

namespace MVC.Tests.Common
{
    public class MessagePagingTests
    {
        [Theory]
        [InlineData(null, 50)]
        [InlineData(0, 50)]
        [InlineData(-10, 50)]
        [InlineData(50, 50)]
        [InlineData(51, 100)]   // Always a whole number of pages
        [InlineData(100, 100)]
        [InlineData(999999, 2000)] // Never more than MaxLimit
        public void Normalize_returns_whole_pages_within_limits(int? input, int expected)
        {
            Assert.Equal(expected, MessagePaging.Normalize(input));
        }
    }
}
