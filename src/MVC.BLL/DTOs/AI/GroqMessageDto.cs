using System.Collections.Generic;

namespace MVC.BLL.DTOs.AI
{
    public class GroqMessageDto
    {
        public string Role { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
    }
}
