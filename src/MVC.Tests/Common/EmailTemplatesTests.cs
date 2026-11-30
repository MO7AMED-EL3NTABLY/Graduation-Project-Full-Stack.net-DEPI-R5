using MVC.BLL.Common;

namespace MVC.Tests.Common
{
    public class EmailTemplatesTests
    {
        [Fact]
        public void Notification_email_encodes_the_text_and_keeps_new_lines()
        {
            var html = EmailTemplates.NotificationEmail("Hi <b>", "line 1\nline <2>");

            Assert.Contains("Hi &lt;b&gt;", html);
            Assert.Contains("line 1<br>line &lt;2&gt;", html);
            Assert.DoesNotContain("<b>", html);
        }
    }
}
