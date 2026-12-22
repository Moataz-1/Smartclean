using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Smartclean.Application.Services;
using Smartclean.Contracts.Sharing;

namespace Smartclean.infrastructure.Services
{
    public class ImageManagementService : IImageManagementService
    {
        private readonly IFileProvider fileProvider;

        public ImageManagementService(IFileProvider fileProvider)
        {
            this.fileProvider = fileProvider;
        }
        public async Task<List<string>> AddImageAsync(IFormFileCollection? files, string src)
        {
            var SaveImageSrc = new List<string>();
            if (files is null || string.IsNullOrWhiteSpace(src))
            {
                return SaveImageSrc;
            }

            const string imageFolder = "Products";

            var ImageDirctory = Path.Combine(
                "wwwroot",
                "Image",
                imageFolder);

            if (Directory.Exists(ImageDirctory) is not true)
            {
                Directory.CreateDirectory(ImageDirctory);
            }
            foreach (var file in files)
            {
                if (file.Length > 0)
                {
                    var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
                    var allowedExtensions = new[] { ".jpg", ".jpeg", ".png", ".webp" };
                    if (!allowedExtensions.Contains(extension) ||
                        file.Length > ImageUploadLimits.MaxFileBytes)
                    {
                        continue;
                    }

                    if (!await HasValidImageSignatureAsync(file, extension))
                    {
                        continue;
                    }

                    var ImageName = $"{Guid.NewGuid():N}{extension}";
                    var ImageSrc = $"Image/{imageFolder}/{ImageName}";
                    var root = Path.Combine(ImageDirctory, ImageName);
                    using (FileStream stream = new FileStream(root, FileMode.CreateNew))
                    {
                        await file.CopyToAsync(stream);
                    }
                    SaveImageSrc.Add(ImageSrc);
                }
            }
            return SaveImageSrc;
        }

        private static async Task<bool> HasValidImageSignatureAsync(
    IFormFile file,
    string extension)
        {
            using var stream = file.OpenReadStream();

            var header = new byte[12];

            var bytesRead = await stream.ReadAtLeastAsync(
                header.AsMemory(),
                header.Length,
                throwOnEndOfStream: false);

            return extension switch
            {
                ".jpg" or ".jpeg" =>
                    bytesRead >= 3 &&
                    header[0] == 0xFF &&
                    header[1] == 0xD8 &&
                    header[2] == 0xFF,

                ".png" =>
                    bytesRead >= 8 &&
                    header.AsSpan(0, 8).SequenceEqual(
                        new byte[]
                        {
                    0x89, 0x50, 0x4E, 0x47,
                    0x0D, 0x0A, 0x1A, 0x0A
                        }),

                ".webp" =>
                    bytesRead >= 12 &&
                    header.AsSpan(0, 4).SequenceEqual("RIFF"u8) &&
                    header.AsSpan(8, 4).SequenceEqual("WEBP"u8),

                _ => false
            };
        }

        public Task DeleteImageAsync(string src)
        {
            if (string.IsNullOrWhiteSpace(src))
            {
                return Task.CompletedTask;
            }

            var normalizedPath = src.Replace('\\', '/');
            var parts = normalizedPath.Split('/');

            if (parts.Length != 3 ||
                parts[0] != "Image" ||
                parts.Skip(1).Any(part =>
                    string.IsNullOrWhiteSpace(part) ||
                    part is "." or ".." ||
                    part.Contains(':') ||
                    part.EndsWith('.') ||
                    part.EndsWith(' ') ||
                    part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
            {
                throw new InvalidOperationException(
                    "Invalid image storage path.");
            }

            var info = fileProvider.GetFileInfo(normalizedPath);

            if (!info.Exists || info.IsDirectory ||
                string.IsNullOrWhiteSpace(info.PhysicalPath))
            {
                return Task.CompletedTask;
            }

            var imageRoot = Path.GetFullPath(
                Path.Combine("wwwroot", "Image"));

            var filePath = Path.GetFullPath(info.PhysicalPath);

            var relativePath = Path.GetRelativePath(
                imageRoot, filePath);

            if (Path.IsPathRooted(relativePath) ||
                relativePath == ".." ||
                relativePath.StartsWith(
                    ".." + Path.DirectorySeparatorChar))
            {
                throw new InvalidOperationException(
                    "Image path is outside the allowed directory.");
            }

            var directory = Path.GetDirectoryName(filePath)!;

            if ((File.GetAttributes(imageRoot) &
                 FileAttributes.ReparsePoint) != 0 ||
                (File.GetAttributes(directory) &
                 FileAttributes.ReparsePoint) != 0 ||
                (File.GetAttributes(filePath) &
                 FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidOperationException(
                    "Symbolic links are not allowed.");
            }

            File.Delete(filePath);

            return Task.CompletedTask;
        }
    }
}

