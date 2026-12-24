namespace Needis.Web.Helpers;

public static class ImageUploadHelper
{
    private static readonly string[] AllowedExtensions =
        [".jpg", ".jpeg", ".png", ".webp", ".svg"];

    private const long MaxSizeBytes = 3 * 1024 * 1024; // 3 MB

    public static async Task<(bool Ok, string Error, string Path)> SaveAsync(
        IFormFile file,
        string webRootPath,
        string relativeFolder)
    {
        return await UploadSecurity.SaveAsync(file, UploadKind.Image, AllowedExtensions, MaxSizeBytes, webRootPath, relativeFolder, "Image");
    }
}
