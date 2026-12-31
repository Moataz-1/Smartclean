using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Smartclean.IntegrationTests.Fixtures;

public sealed record LocalSmtpScenario(
    int DataResponseCode = 250,
    bool RejectAuthentication = false,
    bool DisconnectBeforeGreeting = false,
    bool HoldBeforeGreeting = false,
    bool DisconnectAfterAcceptance = false,
    TimeSpan? FinalResponseDelay = null);

public sealed record LocalSmtpExchange(
    bool Tls,
    bool Authenticated,
    bool Accepted,
    int ResponseCode,
    string Message);

public sealed class LocalSmtpServerFixture : IAsyncLifetime
{
    public const string CertificatePathEnvironmentVariable =
        "SMARTCLEAN_TEST_SMTP_CERTIFICATE_PATH";
    public const string CertificatePasswordEnvironmentVariable =
        "SMARTCLEAN_TEST_SMTP_CERTIFICATE_PASSWORD";

    private readonly ConcurrentQueue<LocalSmtpScenario> _scenarios = new();
    private readonly ConcurrentQueue<LocalSmtpExchange> _exchanges = new();
    private readonly ConcurrentQueue<string> _serverDiagnostics = new();
    private readonly ConcurrentQueue<string> _authenticationMechanisms = new();
    private readonly CancellationTokenSource _stopping = new();
    private TcpListener? _listener;
    private X509Certificate2? _certificate;
    private Task? _serverTask;
    private int _authenticationAttempts;
    private int _connectionCount;

    public int Port { get; private set; }
    public string UserName { get; } = $"test-{Guid.NewGuid():N}";
    public string Password { get; } = Guid.NewGuid().ToString("N");
    public IReadOnlyCollection<LocalSmtpExchange> Exchanges => _exchanges.ToArray();
    public IReadOnlyCollection<string> ServerDiagnostics => _serverDiagnostics.ToArray();
    public IReadOnlyCollection<string> AuthenticationMechanisms => _authenticationMechanisms.ToArray();
    public int AuthenticationAttempts => Volatile.Read(ref _authenticationAttempts);
    public int ConnectionCount => Volatile.Read(ref _connectionCount);

    public ValueTask InitializeAsync()
    {
        var certificatePath = Environment.GetEnvironmentVariable(
            CertificatePathEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(certificatePath))
        {
            throw new InvalidOperationException(
                $"Set {CertificatePathEnvironmentVariable} to a trusted PFX certificate whose subject alternative name includes localhost.");
        }

        var certificatePassword = Environment.GetEnvironmentVariable(
            CertificatePasswordEnvironmentVariable);
        X509Certificate2 certificate;
        try
        {
            var keyStorageFlags = OperatingSystem.IsWindows()
                ? X509KeyStorageFlags.UserKeySet
                : X509KeyStorageFlags.EphemeralKeySet;
            certificate = X509CertificateLoader.LoadPkcs12FromFile(
                certificatePath,
                certificatePassword,
                keyStorageFlags);
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException(
                $"Could not load the local SMTP test certificate. {SanitizeDiagnostic(exception.GetType().Name + ": " + exception.Message, certificatePath, certificatePassword)}");
        }

        try
        {
            if (!certificate.HasPrivateKey)
            {
                throw new InvalidOperationException(
                    "The local SMTP test certificate must include its private key.");
            }

            var now = DateTime.UtcNow;
            if (now < certificate.NotBefore.ToUniversalTime() ||
                now >= certificate.NotAfter.ToUniversalTime())
            {
                throw new InvalidOperationException(
                    "The local SMTP test certificate is not currently valid.");
            }

            var dnsNames = certificate.Extensions
                .OfType<X509SubjectAlternativeNameExtension>()
                .SelectMany(extension => extension.EnumerateDnsNames());
            if (!dnsNames.Contains("localhost", StringComparer.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "The local SMTP test certificate subject alternative name must include localhost.");
            }

            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _certificate = certificate;
            _serverTask = AcceptClientsAsync(_stopping.Token);
            return ValueTask.CompletedTask;
        }
        catch
        {
            _listener?.Stop();
            _listener = null;
            _certificate = null;
            certificate.Dispose();
            throw;
        }
    }

    public Dictionary<string, string?> CreateEmailSettings() => new()
    {
        ["EmailSettings:smtp"] = "localhost",
        ["EmailSettings:From"] = "smartclean-test-sender@example.invalid",
        ["EmailSettings:userName"] = UserName,
        ["EmailSettings:Password"] = Password,
        ["EmailSettings:Port"] = Port.ToString()
    };

    public void EnqueueScenario(LocalSmtpScenario scenario) =>
        _scenarios.Enqueue(scenario);

    public void Reset()
    {
        while (_scenarios.TryDequeue(out _)) { }
        while (_exchanges.TryDequeue(out _)) { }
        while (_serverDiagnostics.TryDequeue(out _)) { }
        while (_authenticationMechanisms.TryDequeue(out _)) { }
        Interlocked.Exchange(ref _authenticationAttempts, 0);
        Interlocked.Exchange(ref _connectionCount, 0);
    }

    private async Task AcceptClientsAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener!.AcceptTcpClientAsync(cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (SocketException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            Interlocked.Increment(ref _connectionCount);
            var scenario = _scenarios.TryDequeue(out var next)
                ? next
                : new LocalSmtpScenario();

            try
            {
                await HandleClientAsync(client, scenario, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                client.Dispose();
                break;
            }
            catch (IOException exception)
            {
                RecordServerDiagnostic(exception);
                client.Dispose();
            }
            catch (SocketException exception)
            {
                RecordServerDiagnostic(exception);
                client.Dispose();
            }
            catch (AuthenticationException exception)
            {
                RecordServerDiagnostic(exception);
                client.Dispose();
            }
            catch (Exception exception)
            {
                RecordServerDiagnostic(exception);
                client.Dispose();
            }
        }
    }

    private void RecordServerDiagnostic(Exception exception)
    {
        var detail = $"{exception.GetType().FullName} (HResult=0x{exception.HResult:X8}): {exception.Message}";
        if (exception.InnerException is { } inner)
        {
            detail += $" | Inner={inner.GetType().FullName} (HResult=0x{inner.HResult:X8}): {inner.Message}";
        }

        _serverDiagnostics.Enqueue(SanitizeDiagnostic(detail));
    }

    private string SanitizeDiagnostic(
        string detail,
        string? certificatePath = null,
        string? certificatePassword = null)
    {
        var secrets = new[]
        {
            UserName,
            Password,
            certificatePath,
            certificatePassword,
            Environment.GetEnvironmentVariable(CertificatePathEnvironmentVariable),
            Environment.GetEnvironmentVariable(CertificatePasswordEnvironmentVariable)
        };

        foreach (var secret in secrets.Where(value => !string.IsNullOrEmpty(value)))
        {
            detail = detail.Replace(secret!, "[redacted]", StringComparison.Ordinal);
        }

        return detail;
    }

    private async Task HandleClientAsync(
        TcpClient client,
        LocalSmtpScenario scenario,
        CancellationToken cancellationToken)
    {
        using (client)
        {
            if (scenario.DisconnectBeforeGreeting)
            {
                return;
            }

            if (scenario.HoldBeforeGreeting)
            {
                await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);
            }

            Stream stream = client.GetStream();
            SslStream? secureStream = null;
            var tls = false;
            var authenticated = false;
            try
            {
                await WriteLineAsync(stream, "220 localhost ESMTP ready", cancellationToken);

                while (!cancellationToken.IsCancellationRequested)
                {
                    var command = await ReadLineAsync(stream, cancellationToken);
                    if (command is null)
                    {
                        return;
                    }

                    if (command.StartsWith("EHLO ", StringComparison.OrdinalIgnoreCase) ||
                        command.StartsWith("HELO ", StringComparison.OrdinalIgnoreCase))
                    {
                        await WriteLineAsync(stream, "250-localhost", cancellationToken);
                        if (!tls)
                        {
                            await WriteLineAsync(stream, "250-STARTTLS", cancellationToken);
                        }

                        await WriteLineAsync(stream, "250 AUTH PLAIN LOGIN", cancellationToken);
                        continue;
                    }

                    if (command.Equals("STARTTLS", StringComparison.OrdinalIgnoreCase))
                    {
                        await WriteLineAsync(stream, "220 2.0.0 Begin TLS", cancellationToken);
                        secureStream = new SslStream(stream, leaveInnerStreamOpen: true);
                        await secureStream.AuthenticateAsServerAsync(
                            new SslServerAuthenticationOptions
                            {
                                ServerCertificate = _certificate,
                                EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13
                            },
                            cancellationToken);
                        stream = secureStream;
                        tls = true;
                        continue;
                    }

                    if (command.StartsWith("AUTH ", StringComparison.OrdinalIgnoreCase))
                    {
                        Interlocked.Increment(ref _authenticationAttempts);
                        var authParts = command.Split(
                            ' ',
                            3,
                            StringSplitOptions.RemoveEmptyEntries);
                        if (authParts.Length >= 2)
                        {
                            _authenticationMechanisms.Enqueue(
                                authParts[1].ToUpperInvariant());
                        }

                        var credentials = await ReadCredentialsAsync(
                            stream,
                            command,
                            cancellationToken);
                        authenticated = !scenario.RejectAuthentication &&
                            credentials.UserName == UserName &&
                            credentials.Password == Password;
                        await WriteLineAsync(
                            stream,
                            authenticated
                                ? "235 2.7.0 Authentication successful"
                                : "535 5.7.8 Authentication rejected",
                            cancellationToken);
                        continue;
                    }

                    if (command.StartsWith("MAIL FROM:", StringComparison.OrdinalIgnoreCase) ||
                        command.StartsWith("RCPT TO:", StringComparison.OrdinalIgnoreCase))
                    {
                        await WriteLineAsync(stream, "250 2.1.0 Accepted", cancellationToken);
                        continue;
                    }

                    if (command.Equals("DATA", StringComparison.OrdinalIgnoreCase))
                    {
                        await WriteLineAsync(stream, "354 End data with <CR><LF>.<CR><LF>", cancellationToken);
                        var message = await ReadMessageAsync(stream, cancellationToken);
                        if (scenario.FinalResponseDelay is { } delay)
                        {
                            await Task.Delay(delay, cancellationToken);
                        }

                        var accepted = scenario.DataResponseCode is >= 200 and < 300;
                        _exchanges.Enqueue(new LocalSmtpExchange(
                            tls,
                            authenticated,
                            accepted,
                            scenario.DataResponseCode,
                            message));
                        await WriteLineAsync(
                            stream,
                            ResponseFor(scenario.DataResponseCode),
                            cancellationToken);
                        continue;
                    }

                    if (command.Equals("QUIT", StringComparison.OrdinalIgnoreCase))
                    {
                        if (scenario.DisconnectAfterAcceptance)
                        {
                            return;
                        }

                        await WriteLineAsync(stream, "221 2.0.0 Bye", cancellationToken);
                        return;
                    }

                    await WriteLineAsync(stream, "250 2.0.0 OK", cancellationToken);
                }
            }
            finally
            {
                secureStream?.Dispose();
            }
        }
    }

    private async Task<(string UserName, string Password)> ReadCredentialsAsync(
        Stream stream,
        string command,
        CancellationToken cancellationToken)
    {
        var parts = command.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            return (string.Empty, string.Empty);
        }

        if (parts[1].Equals("PLAIN", StringComparison.OrdinalIgnoreCase))
        {
            var encoded = parts.Length == 3
                ? parts[2]
                : await ReadContinuationAsync(stream, cancellationToken);
            var values = Encoding.UTF8.GetString(Convert.FromBase64String(encoded))
                .Split('\0');
            return values.Length >= 3
                ? (values[^2], values[^1])
                : (string.Empty, string.Empty);
        }

        if (parts[1].Equals("LOGIN", StringComparison.OrdinalIgnoreCase))
        {
            await WriteLineAsync(stream, "334 VXNlcm5hbWU6", cancellationToken);
            var userName = Encoding.UTF8.GetString(Convert.FromBase64String(
                await ReadContinuationAsync(stream, cancellationToken)));
            await WriteLineAsync(stream, "334 UGFzc3dvcmQ6", cancellationToken);
            var password = Encoding.UTF8.GetString(Convert.FromBase64String(
                await ReadContinuationAsync(stream, cancellationToken)));
            return (userName, password);
        }

        return (string.Empty, string.Empty);
    }

    private static async Task<string> ReadContinuationAsync(
        Stream stream,
        CancellationToken cancellationToken)
    {
        var value = await ReadLineAsync(stream, cancellationToken);
        return value ?? string.Empty;
    }

    private static async Task<string> ReadMessageAsync(
        Stream stream,
        CancellationToken cancellationToken)
    {
        var builder = new StringBuilder();
        while (true)
        {
            var line = await ReadLineAsync(stream, cancellationToken)
                ?? throw new IOException("SMTP client disconnected during DATA.");
            if (line == ".")
            {
                return builder.ToString();
            }

            builder.AppendLine(line.StartsWith("..", StringComparison.Ordinal)
                ? line[1..]
                : line);
        }
    }

    private static async Task<string?> ReadLineAsync(
        Stream stream,
        CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var singleByte = new byte[1];
        while (true)
        {
            var count = await stream.ReadAsync(singleByte.AsMemory(), cancellationToken);
            if (count == 0)
            {
                return buffer.Length == 0
                    ? null
                    : Encoding.UTF8.GetString(buffer.ToArray()).TrimEnd('\r');
            }

            if (singleByte[0] == (byte)'\n')
            {
                return Encoding.UTF8.GetString(buffer.ToArray()).TrimEnd('\r');
            }

            buffer.WriteByte(singleByte[0]);
        }
    }

    private static async Task WriteLineAsync(
        Stream stream,
        string line,
        CancellationToken cancellationToken)
    {
        var bytes = Encoding.UTF8.GetBytes(line + "\r\n");
        await stream.WriteAsync(bytes.AsMemory(), cancellationToken);
        await stream.FlushAsync(cancellationToken);
    }

    private static string ResponseFor(int statusCode) => statusCode switch
    {
        >= 200 and < 300 => $"{statusCode} 2.0.0 Message accepted",
        >= 400 and < 500 => $"{statusCode} 4.3.0 Temporary SMTP failure",
        >= 500 and < 600 => $"{statusCode} 5.1.1 Permanent SMTP failure",
        _ => $"{statusCode} 5.5.1 SMTP test response"
    };

    public async ValueTask DisposeAsync()
    {
        _stopping.Cancel();
        _listener?.Stop();
        try
        {
            if (_serverTask is not null)
            {
                await _serverTask.WaitAsync(TimeSpan.FromSeconds(5));
            }
        }
        finally
        {
            _certificate?.Dispose();
            _stopping.Dispose();
        }
    }
}
