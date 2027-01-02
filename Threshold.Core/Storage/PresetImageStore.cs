using System.Security.Cryptography;
using System.Text;
namespace Threshold.Core.Storage;

public sealed class PresetImageStore(string storageDirectory)
{
    private readonly string _directory = Path.Combine(Path.GetFullPath(storageDirectory), "PresetImages");

    public async Task<string> StoreAsync(Stream jpegImage, string imageUrl, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(jpegImage);

        var fileName = GetFileNameFromUrl(imageUrl);
        var path = Path.Combine(_directory, fileName);

        Directory.CreateDirectory(_directory);

        if (File.Exists(path))
        {
            return fileName;
        }

        var temporaryPath = Path.Combine(_directory, $"{Guid.NewGuid():N}.tmp");

        try
        {
            await using (var output = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
            {
                await jpegImage.CopyToAsync(output, cancellationToken);
            }

            try
            {
                File.Move(temporaryPath, path);
            }
            catch (IOException) when (File.Exists(path))
            {
                return fileName;
            }

            return fileName;
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    public async Task<byte[]?> LoadAsync(string fileName, CancellationToken cancellationToken = default)
    {
        var path = GetPath(fileName);

        if (!File.Exists(path))
        {
            return null;
        }

        return await File.ReadAllBytesAsync(path, cancellationToken);
    }

    public bool Delete(string fileName)
    {
        var path = GetPath(fileName);

        if (!File.Exists(path))
        {
            return false;
        }

        File.Delete(path);

        return true;
    }

    private string GetPath(string fileName)
    {
        var name = fileName.Replace("PresetImages/", "", StringComparison.Ordinal);

        ValidateFileName(name);

        return Path.Combine(_directory, name);
    }

    private static string GetFileNameFromUrl(string imageUrl)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(imageUrl);

        // The full URL is hashed so two different URLs with the same basename never share a file.
        // The basename's extension is kept only for readability and only when it is plain ASCII.
        var path = Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri) ? uri.AbsolutePath : imageUrl.Split('?', '#')[0];
        var extension = Path.GetExtension(Path.GetFileName(path));
        var safeExtension = extension.Length is > 1 and <= 10 && extension.Skip(1).All(char.IsAsciiLetterOrDigit) ? extension : "";
        var fileName = $"{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(imageUrl)))}{safeExtension}";

        ValidateFileName(fileName);

        return fileName;
    }

    private static void ValidateFileName(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) || fileName is "." or ".." || fileName != Path.GetFileName(fileName) || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new ArgumentException("Invalid preset image filename.", nameof(fileName));
        }
    }
}
