using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MVC.BLL.AI
{
    public class GroqOptions
    {
        public string ApiKey { get; set; } = string.Empty;
        public string Model { get; set; } = "openai/gpt-oss-120b";
    }
}
