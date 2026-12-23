using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Smartclean.Application.Services;
using Smartclean.API.Observability;
using Smartclean.infrastructure.Data;

namespace Smartclean.API.BackgroundServices
{
    public class ImageCleanupBackgroundService : BackgroundService
    {
        private readonly IServiceScopeFactory scopeFactory;
        private readonly ILogger<ImageCleanupBackgroundService> logger;
        private readonly IConfiguration configuration;
        private readonly PhysicalFileProvider fileProvider;
        private readonly SmartcleanTelemetry telemetry;

        public ImageCleanupBackgroundService(
            IServiceScopeFactory scopeFactory,
            ILogger<ImageCleanupBackgroundService> logger,
            IConfiguration configuration,
            PhysicalFileProvider fileProvider,
            SmartcleanTelemetry telemetry)
        {
            this.scopeFactory = scopeFactory;
            this.logger = logger;
            this.configuration = configuration;
            this.fileProvider = fileProvider;
            this.telemetry = telemetry;
        }

        protected override async Task ExecuteAsync(
            CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await CleanupAsync(stoppingToken);
                    telemetry.RecordImageCleanupResult(true);

                    await Task.Delay(
                        TimeSpan.FromHours(6),
                        stoppingToken);
                }
                catch (OperationCanceledException)
                    when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    telemetry.RecordImageCleanupResult(false);
                    logger.LogWarning(
                        "Image cleanup failed. ErrorType: {ErrorType}",
                        ex.GetType().Name);

                    await Task.Delay(
                        TimeSpan.FromMinutes(10),
                        stoppingToken);
                }
            }
        }

        private async Task CleanupAsync(
            CancellationToken stoppingToken)
        {
            var directory = Path.Combine(
                fileProvider.Root, "Image", "Products");

            if (!Directory.Exists(directory))
            {
                return;
            }

            await using var scope =
                scopeFactory.CreateAsyncScope();

            var context = scope.ServiceProvider
                .GetRequiredService<AppDbContext>();

            var imageService = scope.ServiceProvider
                .GetRequiredService<IImageManagementService>();

            var cutoff = DateTime.UtcNow.AddHours(-24);

            var deleteOrphans = configuration
                .GetValue<bool>("ImageCleanup:DeleteOrphans");

            foreach (var filePath in Directory.EnumerateFiles(directory))
            {
                stoppingToken.ThrowIfCancellationRequested();

                var fileName = Path.GetFileName(filePath);

                var extension = Path.GetExtension(fileName)
                    .ToLowerInvariant();

                if (!Guid.TryParseExact(
                    Path.GetFileNameWithoutExtension(fileName),
                    "N",
                    out _))
                {
                    continue;
                }

                if (extension is not
                    (".jpg" or ".jpeg" or ".png" or ".webp"))
                {
                    continue;
                }

                if (File.GetLastWriteTimeUtc(filePath) > cutoff ||
                    (File.GetAttributes(filePath) &
                     FileAttributes.ReparsePoint) != 0)
                {
                    continue;
                }

                var imagePath = $"Image/Products/{fileName}";
                var normalizedPath = imagePath.ToLowerInvariant();

                var isReferenced = await context.Photos
                    .AsNoTracking()
                    .AnyAsync(photo =>
                        photo.ImageName.Replace("\\", "/")
                            .ToLower() == normalizedPath,
                        stoppingToken);

                if (isReferenced)
                {
                    continue;
                }

                if (!deleteOrphans)
                {
                    logger.LogInformation(
                        "Orphan image detected: {ImagePath}",
                        imagePath);

                    continue;
                }

                try
                {
                    await imageService.DeleteImageAsync(imagePath);
                }
                catch (Exception ex)
                {
                    telemetry.RecordImageDeletionFailure();
                    logger.LogWarning(
                        "Orphan cleanup failed. ErrorType: {ErrorType}",
                        ex.GetType().Name);
                }
            }
        }
    }
}