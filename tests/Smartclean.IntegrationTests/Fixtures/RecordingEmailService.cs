using Smartclean.Application.Services;
using Smartclean.Contracts.DTO;

namespace Smartclean.IntegrationTests.Fixtures;

public sealed class RecordingEmailService : IEmailService
{
    private readonly List<EmailDTO> _messages = [];

    public IReadOnlyList<EmailDTO> Messages
    {
        get
        {
            lock (_messages)
            {
                return _messages.ToArray();
            }
        }
    }

    public Func<EmailDTO, CancellationToken, Task>? OnSend { get; set; }

    public async Task SendEmail(
        EmailDTO emailDTO,
        CancellationToken cancellationToken = default)
    {
        lock (_messages)
        {
            _messages.Add(emailDTO);
        }

        if (OnSend is not null)
        {
            await OnSend(emailDTO, cancellationToken);
        }
    }
}
