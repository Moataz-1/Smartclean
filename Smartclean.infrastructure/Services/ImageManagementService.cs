using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Smartclean.Application.Services;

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

            var safeSource = string.Concat(src.Select(character =>
                Path.GetInvalidFileNameChars().Contains(character) ? '_' : character));
            var ImageDirctory = Path.Combine("wwwroot", "Image", safeSource);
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
                    if (!allowedExtensions.Contains(extension) || file.Length > 5 * 1024 * 1024)
                    {
                        continue;
                    }

                    var ImageName = $"{Guid.NewGuid():N}{extension}";
                    var ImageSrc = $"Image/{safeSource}/{ImageName}";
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

        public Task DeleteImageAsync(string src)
        {
            var info = fileProvider.GetFileInfo(src);
            var root = info.PhysicalPath;
            if (!string.IsNullOrEmpty(root))
            {
                File.Delete(root);
            }

            return Task.CompletedTask;
        }
    }
}

