using Microsoft.AspNetCore.Http;

namespace Smartclean.Application.Services
{
    public interface IImageManagementService
    {
        Task<List<string>> AddImageAsync(
            IFormFileCollection? files, string src);

        Task DeleteImageAsync(string src);

        Task<bool> ValidateImagesAsync(
            IFormFileCollection? files);
    }
}