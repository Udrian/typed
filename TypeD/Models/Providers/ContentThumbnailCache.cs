using System.Security.Cryptography;
using System.Text;
using Avalonia.Media.Imaging;
using TypeD.Models.Data;

namespace TypeD.Models.Providers
{
    internal sealed class ContentThumbnailCache
    {
        private readonly string DirectoryPath;
        private readonly Action<string> Log;

        public ContentThumbnailCache(string directoryPath, Action<string> log)
        {
            DirectoryPath = directoryPath;
            Log = log;
        }

        public async Task<Bitmap> GetAsync(Content content)
        {
            if (!content.CacheThumbnail)
                return await content.CreateThumbnailAsync();

            var type = content.GetType();
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            hash.AppendData(Encoding.UTF8.GetBytes(
                $"{type.FullName}\n{type.Module.ModuleVersionId}\n{Path.GetFullPath(content.Path)}\n{content.ThumbnailCacheKey}\n"));
            hash.AppendData(content.Data);
            var path = Path.Combine(DirectoryPath, Convert.ToHexString(hash.GetHashAndReset()) + ".png");

            if (File.Exists(path))
            {
                try
                {
                    using var stream = File.OpenRead(path);
                    return new Bitmap(stream);
                }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is ArgumentException)
                {
                    Log($"Could not read cached thumbnail '{path}'; regenerating: {exception.Message}");
                }
            }

            var thumbnail = await content.CreateThumbnailAsync();
            if (thumbnail == null)
                return null;

            var temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(DirectoryPath);
                thumbnail.Save(temporaryPath, PngBitmapEncoderOptions.Default);
                File.Move(temporaryPath, path, overwrite: true);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                Log($"Could not cache thumbnail '{path}': {exception.Message}");
            }
            finally
            {
                try
                {
                    File.Delete(temporaryPath);
                }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
                {
                    Log($"Could not remove temporary thumbnail '{temporaryPath}': {exception.Message}");
                }
            }
            return thumbnail;
        }
    }
}
