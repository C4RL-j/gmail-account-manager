using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GoogleAccountManager.Services;

/// <summary>Reads user-selected pictures and owns only the versioned avatar files it creates.</summary>
public sealed class AvatarService
{
    private const long MaximumFileBytes = 32L * 1024 * 1024;
    private const int MaximumDecodedSide = 512;
    private const int MaximumSourceSide = 32_768;
    private const long MaximumSourcePixels = 100_000_000;

    public AvatarService(string? avatarDirectory = null)
    {
        try
        {
            AvatarDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(avatarDirectory ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "GoogleAccountManager", "Avatars")));
        }
        catch (Exception exception) when (IsFileOrImageError(exception))
        {
            throw new AccountRepositoryException("The local avatar folder is unavailable.", exception);
        }
    }

    public string AvatarDirectory { get; }

    public ImageSource LoadPreview(string sourcePath)
    {
        if (string.IsNullOrWhiteSpace(sourcePath))
            throw new AccountRepositoryException("Choose a PNG or JPEG image first.");

        try
        {
            var extension = Path.GetExtension(sourcePath);
            var isPng = extension.Equals(".png", StringComparison.OrdinalIgnoreCase);
            var isJpeg = extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase);
            if (!isPng && !isJpeg)
                throw new AccountRepositoryException("Choose a PNG or JPEG image (.png, .jpg, or .jpeg).");

            using var stream = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length > MaximumFileBytes)
                throw new AccountRepositoryException("Choose an image smaller than 32 MB.");

            Span<byte> signature = stackalloc byte[8];
            var signatureLength = stream.Read(signature);
            var matchesPng = signatureLength == 8
                && signature.SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            var matchesJpeg = signatureLength >= 3 && signature[0] == 255 && signature[1] == 216 && signature[2] == 255;
            if ((isPng && !matchesPng) || (isJpeg && !matchesJpeg))
                throw InvalidImage();

            stream.Position = 0;
            var decoder = BitmapDecoder.Create(stream,
                BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile,
                BitmapCacheOption.None);
            if ((isPng && decoder is not PngBitmapDecoder)
                || (isJpeg && decoder is not JpegBitmapDecoder)
                || decoder.Frames.Count == 0)
                throw InvalidImage();

            var width = decoder.Frames[0].PixelWidth;
            var height = decoder.Frames[0].PixelHeight;
            if (width <= 0 || height <= 0 || width > MaximumSourceSide || height > MaximumSourceSide
                || (long)width * height > MaximumSourcePixels)
                throw new AccountRepositoryException("This image is too large to use as an avatar. Choose a smaller image.");

            stream.Position = 0;
            var preview = new BitmapImage();
            preview.BeginInit();
            preview.CacheOption = BitmapCacheOption.OnLoad;
            // A fresh stream avoids URI caching; IgnoreImageCache itself requires a non-null UriSource.
            preview.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            preview.StreamSource = stream;
            if (width >= height)
                preview.DecodePixelWidth = Math.Min(width, MaximumDecodedSide);
            else
                preview.DecodePixelHeight = Math.Min(height, MaximumDecodedSide);
            preview.EndInit();
            if (preview.CanFreeze) preview.Freeze();
            return preview;
        }
        catch (FileNotFoundException exception)
        {
            throw new AccountRepositoryException("The selected image is no longer available. Choose another file.", exception);
        }
        catch (DirectoryNotFoundException exception)
        {
            throw new AccountRepositoryException("The selected image is no longer available. Choose another file.", exception);
        }
        catch (Exception exception) when (IsFileOrImageError(exception))
        {
            throw InvalidImage(exception);
        }
    }

    public string CreateManagedCopy(Guid accountId, string sourcePath)
    {
        ValidateAccountId(accountId);
        var preview = (BitmapSource)LoadPreview(sourcePath);
        string? temporaryPath = null;
        var temporaryCreated = false;
        try
        {
            Directory.CreateDirectory(AvatarDirectory);
            var managedPath = Path.Combine(AvatarDirectory, $"{accountId:N}-{Guid.NewGuid():N}.png");
            temporaryPath = managedPath + ".tmp";
            var side = Math.Min(preview.PixelWidth, preview.PixelHeight);
            var square = new CroppedBitmap(preview, new Int32Rect(
                (preview.PixelWidth - side) / 2, (preview.PixelHeight - side) / 2, side, side));
            if (square.CanFreeze) square.Freeze();

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(square));
            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                temporaryCreated = true;
                encoder.Save(stream);
                stream.Flush(flushToDisk: true);
            }

            // A new version becomes visible only after its complete PNG has been written.
            File.Move(temporaryPath, managedPath, overwrite: false);
            temporaryCreated = false;
            return managedPath;
        }
        catch (Exception exception) when (IsFileOrImageError(exception))
        {
            throw new AccountRepositoryException("Could not save the local avatar. Check that the avatar folder is accessible and try again.", exception);
        }
        finally
        {
            if (temporaryCreated && temporaryPath is not null)
            {
                try { File.Delete(temporaryPath); }
                catch (Exception exception) when (IsFileOrImageError(exception)) { }
            }
        }
    }

    public void DeleteManagedCopy(Guid accountId, string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        ValidateAccountId(accountId);
        try
        {
            var fullPath = Path.GetFullPath(path);
            var directory = Path.GetDirectoryName(fullPath);
            var filename = Path.GetFileName(fullPath);
            if (!string.Equals(directory, AvatarDirectory, StringComparison.OrdinalIgnoreCase)
                || !filename.StartsWith($"{accountId:N}-", StringComparison.OrdinalIgnoreCase)
                || !string.Equals(Path.GetExtension(filename), ".png", StringComparison.OrdinalIgnoreCase)
                || filename.Contains(':'))
            {
                throw new AccountRepositoryException("This picture is not a managed avatar for this account and cannot be removed.");
            }

            // Deleting a missing owned version is harmless; selected source files are never owned here.
            File.Delete(fullPath);
        }
        catch (Exception exception) when (IsFileOrImageError(exception))
        {
            throw new AccountRepositoryException("Could not remove the previous local avatar. Check that the avatar folder is accessible and try again.", exception);
        }
    }

    private static void ValidateAccountId(Guid accountId)
    {
        if (accountId == Guid.Empty)
            throw new AccountRepositoryException("An account is required before saving an avatar.");
    }

    private static AccountRepositoryException InvalidImage(Exception? exception = null) => new(
        "This image could not be opened. Choose a valid, accessible PNG or JPEG image.", exception);

    private static bool IsFileOrImageError(Exception exception) => exception is IOException
        or UnauthorizedAccessException or SecurityException or ArgumentException or NotSupportedException
        or InvalidOperationException or FormatException or COMException or OverflowException or OutOfMemoryException;
}
