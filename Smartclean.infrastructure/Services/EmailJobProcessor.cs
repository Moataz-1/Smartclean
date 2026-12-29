using MailKit.Net.Smtp;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Smartclean.Application.Interfaces;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Application.Services;
using Smartclean.Contracts.DTO;
using Smartclean.Contracts.Sharing;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities;
using Smartclean.Domain.Enums;
using StackExchange.Redis;

namespace Smartclean.infrastructure.Services
{
    public sealed class EmailJobProcessor
        : IEmailJobProcessor
    {
        private readonly UserManager<AppUser> _userManager;

        private readonly IEmailService _emailService;

        private readonly IConfiguration _configuration;

        private readonly IConnectionMultiplexer _redis;
        private readonly IReportMailSource? _reports;

        public EmailJobProcessor(
            UserManager<AppUser> userManager,
            IEmailService emailService,
            IConfiguration configuration,
            IConnectionMultiplexer redis,
            IReportMailSource? reports = null)
        {
            _userManager = userManager;
            _emailService = emailService;
            _configuration = configuration;
            _redis = redis;
            _reports = reports;
        }

        public async Task<EmailJobResult> ProcessAsync(
            EmailJob job,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(job);

            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                return job.Type switch
                {
                    EmailJobType.PasswordReset =>
                        await ProcessPasswordResetAsync(
                            job, cancellationToken),

                    EmailJobType.EmailConfirmation =>
                        await ProcessEmailConfirmationAsync(
                            job, cancellationToken),

                    EmailJobType.Invitation =>
                        await ProcessInvitationAsync(
                            job, cancellationToken),

                    EmailJobType.MonthlyReport => await ProcessMonthlyReportAsync(job, cancellationToken),

                    _ => EmailJobResult.PermanentFailure
                };
            }
            catch (SmtpCommandException ex)
                when ((int)ex.StatusCode is >= 500 and < 600)
            {
                return EmailJobResult.PermanentFailure;
            }
            catch (SmtpCommandException ex)
                when ((int)ex.StatusCode is >= 400 and < 500)
            {
                return EmailJobResult.RetryableFailure;
            }
        }

        private async Task<EmailJobResult> ProcessMonthlyReportAsync(EmailJob job, CancellationToken ct)
        {
            if (_reports is null) return EmailJobResult.PermanentFailure;
            var email = await _reports.PrepareAsync(job.Id, GetSender(), ct);
            if (email is null) return EmailJobResult.Skipped;
            return await SendAsync(email, ct);
        }

        private async Task<EmailJobResult>
            ProcessPasswordResetAsync(
                EmailJob job,
                CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(job.RecipientEmail))
                return EmailJobResult.PermanentFailure;

            if (job.CreatedAtUtc.AddMinutes(30)
                <= DateTime.UtcNow)
            {
                return EmailJobResult.Skipped;
            }

            var user = await _userManager.FindByEmailAsync(
                job.RecipientEmail.Trim());

            if (user is null ||
                !user.EmailConfirmed ||
                string.IsNullOrWhiteSpace(user.Email) ||
                !await _userManager.HasPasswordAsync(user))
            {
                return EmailJobResult.Skipped;
            }

            var allowed = await AcquireSendCooldownAsync(
            $"smartclean:password-reset:{user.Id}",
            job.Id, cancellationToken);

            if (!allowed)
                return EmailJobResult.Skipped;

            cancellationToken.ThrowIfCancellationRequested();

            var token = await _userManager
                .GeneratePasswordResetTokenAsync(user);

            var url = $"{GetFrontendUrl()}/reset" +
                $"#email={Uri.EscapeDataString(user.Email!)}" +
                $"&token={Uri.EscapeDataString(token)}";

            var email = new EmailDTO(
                user.Email!,
                GetSender(),
                "SmartClean – Passwort zurücksetzen",
                PasswordResetEmailBody.Create(url));

            return await SendAsync(email, cancellationToken);
        }

        private async Task<EmailJobResult>
            ProcessEmailConfirmationAsync(
                EmailJob job,
                CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(job.UserId))
                return EmailJobResult.PermanentFailure;

            var user = await _userManager
                .FindByIdAsync(job.UserId);

            if (user is null ||
                user.EmailConfirmed ||
                string.IsNullOrWhiteSpace(user.Email) ||
                !await _userManager.HasPasswordAsync(user))
            {
                return EmailJobResult.Skipped;
            }

            cancellationToken.ThrowIfCancellationRequested();

            var allowed = await AcquireSendCooldownAsync(
            $"smartclean:email-send:confirmation:{user.Id}",
            job.Id,
            cancellationToken);

            if (!allowed)
                return EmailJobResult.Skipped;
            var token = await _userManager
                .GenerateEmailConfirmationTokenAsync(user);

            var url = $"{GetFrontendUrl()}/activ";

            var body = EmailStringBody.send(
                user.Email!,
                token,
                url,
                "Bitte bestätigen Sie Ihre E-Mail-Adresse.");

            var email = new EmailDTO(
                user.Email!,
                GetSender(),
                "SmartClean – E-Mail-Adresse bestätigen",
                body);

            return await SendAsync(email, cancellationToken);
        }

        private async Task<EmailJobResult>
            ProcessInvitationAsync(
                EmailJob job,
                CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(job.UserId))
                return EmailJobResult.PermanentFailure;

            var user = await _userManager
                .FindByIdAsync(job.UserId);

            if (user is null ||
                !user.IsApproved ||
                user.EmailConfirmed ||
                string.IsNullOrWhiteSpace(user.Email) ||
                await _userManager.HasPasswordAsync(user))
            {
                return EmailJobResult.Skipped;
            }
            var roles = await _userManager.GetRolesAsync(user);

            if (roles.Count != 1 ||
                !roles.Any(role =>
                    role == AppRoles.Admin ||
                    role == AppRoles.Employee ||
                    role == AppRoles.Customer))
            {
                return EmailJobResult.Skipped;
            }

            cancellationToken.ThrowIfCancellationRequested();

            var allowed = await AcquireSendCooldownAsync(
                $"smartclean:email-send:invitation:{user.Id}",
                job.Id, cancellationToken);

            if (!allowed)
                return EmailJobResult.Skipped;

            var token = await _userManager
                .GenerateUserTokenAsync(
                    user,
                    TokenOptions.DefaultProvider,
                    InvitationConstants.TokenPurpose);

            var url =
                $"{GetFrontendUrl()}/" +
                $"{InvitationConstants.FrontendRoute}" +
                $"#userId={Uri.EscapeDataString(user.Id)}" +
                $"&token={Uri.EscapeDataString(token)}";

            var email = new EmailDTO(
                user.Email!,
                GetSender(),
                "Ihre Einladung zu SmartClean",
                InvitationEmailBody.Create(user.Name, url));

            return await SendAsync(email, cancellationToken);
        }

        private async Task<bool>
            AcquireSendCooldownAsync(
                string key,
                Guid jobId,
                CancellationToken cancellationToken)
        {
            var database = _redis.GetDatabase();

            const string script = """
                local current = redis.call('GET', KEYS[1])

                if not current or current == ARGV[1] then
                    redis.call(
                        'SET', KEYS[1], ARGV[1],
                        'EX', ARGV[2]
                    )
                    return 1
                end

                return 0
                """;

            var result = await database.ScriptEvaluateAsync(
                script,
                new RedisKey[] { key },
                new RedisValue[]
                {
                    jobId.ToString("N"),
                    300
                }).WaitAsync(cancellationToken);

            return (int)result == 1;
        }

        private async Task<EmailJobResult> SendAsync(
            EmailDTO email,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            await _emailService.SendEmail(
                email, cancellationToken);

            return EmailJobResult.Sent;
        }

        private string GetFrontendUrl()
        {
            var url =
                _configuration["AppSettings:FrontendBaseUrl"];

            if (!Uri.TryCreate(
                    url,
                    UriKind.Absolute,
                    out var uri) ||
                uri.Scheme != Uri.UriSchemeHttps ||
                string.IsNullOrWhiteSpace(uri.Host) ||
                !string.IsNullOrEmpty(uri.Query) ||
                !string.IsNullOrEmpty(uri.Fragment) ||
                !string.IsNullOrEmpty(uri.UserInfo))
            {
                throw new InvalidOperationException(
                    "Invalid frontend URL configuration.");
            }

            return uri.AbsoluteUri.TrimEnd('/');
        }

        private string GetSender()
        {
            return _configuration["EmailSettings:From"]
                ?? throw new InvalidOperationException(
                    "Sender email is missing.");
        }
    }
}
