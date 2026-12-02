using MVC.BLL.DTOs.AI;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MVC.BLL.Interfaces
{
    public interface IGroqAIService
    {
        Task<string> GetChatCompletionAsync(
            List<GroqMessageDto> messages,
            CancellationToken cancellationToken = default);
    }
}