using System.Diagnostics;
using Microsoft.Extensions.Configuration;

namespace Smartclean.infrastructure.Services.EmailAgent;

public interface ILocalPdfExtractor
{
    Task<string> ExtractAsync(byte[] pdf, CancellationToken cancellationToken);
    Task<bool> ScanAsync(byte[] pdf, CancellationToken cancellationToken) => Task.FromResult(false);
}

// Processes untrusted PDFs only through an operator-installed, network-isolated executable wrapper.
// The wrapper contract is documented; no shell, arbitrary arguments, or user-supplied paths.
public sealed class LocalPdfExtractor(IConfiguration config) : ILocalPdfExtractor
{
    public async Task<bool> ScanAsync(byte[] pdf, CancellationToken cancellationToken)
    {
        if (!pdf.AsSpan().StartsWith("%PDF-"u8) || pdf.Length > InboxSynchronizer.MaxPdfBytes) return false;
        var executable = config["EmailAgent:PdfScannerPath"];
        if (string.IsNullOrWhiteSpace(executable) || !Path.IsPathFullyQualified(executable) || !File.Exists(executable)) return false;
        var folder = Directory.CreateTempSubdirectory("smartclean-scan-");
        try
        {
            if (OperatingSystem.IsLinux())
                File.SetUnixFileMode(folder.FullName, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var input = Path.Combine(folder.FullName, "document.pdf");
            await File.WriteAllBytesAsync(input, pdf, cancellationToken);
            var start = new ProcessStartInfo(executable)
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = folder.FullName,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            start.Environment.Clear();
            if (OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable("SystemRoot") is { } systemRoot)
                start.Environment["SystemRoot"] = systemRoot;
            start.ArgumentList.Add(input);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            using var process = Process.Start(start) ?? throw new InvalidOperationException("PDF scanner unavailable.");
            try
            {
                var drain = Task.WhenAll(process.StandardOutput.BaseStream.CopyToAsync(Stream.Null, timeout.Token),
                    process.StandardError.BaseStream.CopyToAsync(Stream.Null, timeout.Token));
                await process.WaitForExitAsync(timeout.Token);
                await drain;
                return process.ExitCode == 0;
            }
            finally
            {
                if (!process.HasExited) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(CancellationToken.None); }
            }
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested) { return false; }
        finally { folder.Delete(recursive: true); }
    }

    public async Task<string> ExtractAsync(byte[] pdf, CancellationToken cancellationToken)
    {
        if (!pdf.AsSpan().StartsWith("%PDF-"u8) || pdf.Length > InboxSynchronizer.MaxPdfBytes)
            throw new InvalidDataException("PDF rejected.");
        var executable = config["EmailAgent:PdfExtractorPath"];
        if (string.IsNullOrWhiteSpace(executable) || !Path.IsPathFullyQualified(executable) || !File.Exists(executable))
            throw new InvalidOperationException("Local PDF isolation wrapper not configured.");
        var folder = Directory.CreateTempSubdirectory("smartclean-pdf-");
        try
        {
            if (OperatingSystem.IsLinux())
                File.SetUnixFileMode(folder.FullName, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var input = Path.Combine(folder.FullName, "document.pdf");
            var output = Path.Combine(folder.FullName, "text.txt");
            await File.WriteAllBytesAsync(input, pdf, cancellationToken);
            var start = new ProcessStartInfo(executable)
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = folder.FullName,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            start.Environment.Clear();
            if (OperatingSystem.IsWindows())
            {
                var systemRoot = Environment.GetEnvironmentVariable("SystemRoot");
                if (systemRoot is not null) start.Environment["SystemRoot"] = systemRoot;
            }
            start.ArgumentList.Add(input);
            start.ArgumentList.Add(output);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(60));
            using var process = Process.Start(start) ?? throw new InvalidOperationException("PDF extraction failed.");
            try
            {
                // Drain streams without collecting/logging potentially sensitive output.
                var drain = Task.WhenAll(process.StandardOutput.BaseStream.CopyToAsync(Stream.Null, timeout.Token),
                    process.StandardError.BaseStream.CopyToAsync(Stream.Null, timeout.Token));
                await process.WaitForExitAsync(timeout.Token);
                await drain;
                if (process.ExitCode != 0 || !File.Exists(output) || new FileInfo(output).LinkTarget is not null || new FileInfo(output).Length > 96000)
                    throw new InvalidDataException("PDF extraction failed or exceeded limits.");
                var result = await File.ReadAllTextAsync(output, timeout.Token);
                if (string.IsNullOrWhiteSpace(result)) throw new InvalidDataException("No extractable text.");
                return result;
            }
            finally
            {
                if (!process.HasExited) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(CancellationToken.None); }
            }
        }
        finally { folder.Delete(recursive: true); }
    }
}
