using MVC.BLL.Common;

namespace MVC.Tests.Common
{
    public class ContactFormatTests
    {
        [Theory]
        [InlineData("01012345678")]
        [InlineData("+201012345678")]
        [InlineData("00201012345678")]
        [InlineData("201012345678")]
        [InlineData("010 1234 5678")]
        [InlineData("(010)-1234-5678")]
        public void Egyptian_mobile_numbers_are_stored_as_plus20(string input)
        {
            Assert.True(ContactFormat.TryNormalizePhone(input, out var phone));
            Assert.Equal("+201012345678", phone);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("0101234567")]   // One digit short
        [InlineData("01312345678")]  // 013 is not an Egyptian mobile prefix
        [InlineData("0223456789")]   // Landline
        [InlineData("abc")]
        public void Invalid_numbers_are_rejected(string? input)
        {
            Assert.False(ContactFormat.TryNormalizePhone(input, out _));
        }

        [Fact]
        public void MaskPhone_hides_the_middle_digits()
        {
            Assert.Equal("+20 101 •••• 678", ContactFormat.MaskPhone("+201012345678"));
        }
    }
}
