using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Ttu.FiberImgApp.Core.Abstractions;
using Ttu.FiberImgApp.Core.Configuration;
using Ttu.FiberImgApp.Core.Models;

namespace Ttu.FiberImgApp.Infrastructure.Sampling;

public sealed class SessionExportService : ISessionExportService
{
    private readonly CaptureOptions _options;
    private readonly AppSettingsState _settings;
    private readonly ILogger<SessionExportService> _logger;

    public SessionExportService(
        IOptions<CaptureOptions> options,
        AppSettingsState settings,
        ILogger<SessionExportService> logger)
    {
        _options = options.Value;
        _settings = settings;
        _logger = logger;
    }

    public async Task<string> SaveSessionAsync(
        SamplingSession session,
        string? customName = null,
        string? imageName = null,
        CancellationToken cancellationToken = default)
    {
        var root = SessionsRoot();
        Directory.CreateDirectory(root);

        var defaultName = session.StartedAt.ToLocalTime().ToString("yyyy-MM-dd_HH-mm-ss");
        var sanitized = SanitizeFolderName(customName);
        var folderBaseName = sanitized.Length == 0 ? defaultName : sanitized;
        var folderName = UniqueDirectoryName(root, folderBaseName);
        var sessionDir = Path.Combine(root, folderName);
        Directory.CreateDirectory(sessionDir);

        var kept = session.Images.Where(i => i.Keep).OrderBy(i => i.Index).ToList();
        if (kept.Count == 0)
        {
            throw new InvalidOperationException("No images left to save. Keep at least one image.");
        }

        // Images are named <name>_1, <name>_2, ... in capture order; a blank name falls back to the folder name.
        var sanitizedImageName = SanitizeFolderName(imageName);
        var imageBaseName = sanitizedImageName.Length == 0 ? folderBaseName : sanitizedImageName;

        var metadata = new List<object>();
        var moved = new List<(CapturedImage Image, string Kind, string Source, string Destination)>();
        var number = 0;
        foreach (var image in kept)
        {
            cancellationToken.ThrowIfCancellationRequested();
            number++;
            var baseName = $"{imageBaseName}_{number}";
            var fileName = UniqueName(sessionDir, baseName, ".png");
            var path = Path.Combine(sessionDir, fileName);
            await File.WriteAllBytesAsync(path, image.PngBytes, cancellationToken).ConfigureAwait(false);

            var cziName = CopyIfPresent(sessionDir, baseName, ".czi", image.CziPath);
            var tiffName = CopyIfPresent(sessionDir, baseName, ".tif", image.TiffPath);
            var bmpName = CopyIfPresent(sessionDir, baseName, ".bmp", image.BmpPath);
            Track(image, "czi", image.CziPath, cziName);
            Track(image, "tif", image.TiffPath, tiffName);
            Track(image, "bmp", image.BmpPath, bmpName);

            metadata.Add(new
            {
                Number = number,
                image.Index,
                image.PositionMm,
                CapturedAt = image.CapturedAt,
                image.Width,
                image.Height,
                image.PixelFormat,
                FileName = fileName,
                CziFileName = cziName,
                TiffFileName = tiffName,
                BmpFileName = bmpName,
                SourceCzi = image.CziPath
            });
        }

        var metaPath = Path.Combine(sessionDir, "session.json");
        var meta = new
        {
            session.Id,
            session.StartedAt,
            session.MinMm,
            session.MaxMm,
            session.RequestedCount,
            SavedCount = kept.Count,
            ImageName = imageBaseName,
            Images = metadata
        };

        await File.WriteAllTextAsync(
            metaPath,
            JsonSerializer.Serialize(meta, new JsonSerializerOptions { WriteIndented = true }),
            cancellationToken).ConfigureAwait(false);

        // Everything is safely in the session folder now: remove the working copies so ZEN's image folder does not
        // fill up over hundreds of runs, and point the images at their saved copies (a second save still works).
        foreach (var (image, kind, source, destination) in moved)
        {
            if (IsWorkingFile(source, root) && SameLength(source, destination))
                TryDelete(source);
            switch (kind)
            {
                case "czi": image.CziPath = destination; break;
                case "tif": image.TiffPath = destination; break;
                case "bmp": image.BmpPath = destination; break;
            }
        }

        var discarded = new SamplingSession();
        discarded.Images.AddRange(session.Images.Where(i => !i.Keep));
        DeleteWorkingFiles(discarded);

        _logger.LogInformation("Saved {Count} images to {Folder}", kept.Count, sessionDir);
        return sessionDir;

        void Track(CapturedImage image, string kind, string? source, string? savedName)
        {
            if (!string.IsNullOrWhiteSpace(source) && savedName is not null)
                moved.Add((image, kind, source, Path.Combine(sessionDir, savedName)));
        }
    }

    public int DeleteWorkingFiles(SamplingSession session)
    {
        var root = SessionsRoot();
        var deleted = 0;
        foreach (var image in session.Images)
        {
            foreach (var path in new[] { image.CziPath, image.TiffPath, image.BmpPath })
            {
                if (!string.IsNullOrWhiteSpace(path) && IsWorkingFile(path, root) && TryDelete(path))
                    deleted++;
            }
        }

        if (deleted > 0)
            _logger.LogInformation("Deleted {Count} working files", deleted);
        return deleted;
    }

    private string SessionsRoot() =>
        !string.IsNullOrWhiteSpace(_settings.SessionsRootPath)
            ? _settings.SessionsRootPath
            : !string.IsNullOrWhiteSpace(_options.SessionsRootPath)
                ? _options.SessionsRootPath
                : AppSettingsState.GetDefaultSessionsRoot();

    /// <summary>
    /// A file the app itself produced while capturing: ZEN snaps are named Capture_*, simulator images sim_*.
    /// Saved session files (in the sessions folder) are never working files.
    /// </summary>
    private static bool IsWorkingFile(string path, string sessionsRoot)
    {
        var name = Path.GetFileName(path);
        var extension = Path.GetExtension(path);
        if (!(name.StartsWith("Capture_", StringComparison.OrdinalIgnoreCase) || name.StartsWith("sim_", StringComparison.OrdinalIgnoreCase)))
            return false;
        if (!(extension.Equals(".czi", StringComparison.OrdinalIgnoreCase)
              || extension.Equals(".tif", StringComparison.OrdinalIgnoreCase)
              || extension.Equals(".bmp", StringComparison.OrdinalIgnoreCase)))
            return false;

        try
        {
            var full = Path.GetFullPath(path);
            var rootFull = Path.GetFullPath(sessionsRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return !full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    private static bool SameLength(string a, string b)
    {
        try { return File.Exists(a) && File.Exists(b) && new FileInfo(a).Length == new FileInfo(b).Length; }
        catch (IOException) { return false; }
    }

    private bool TryDelete(string path)
    {
        try
        {
            if (!File.Exists(path))
                return false;
            File.Delete(path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Could not delete working file {Path}", path);
            return false;
        }
    }

    private static string? CopyIfPresent(string sessionDir, string baseName, string extension, string? sourcePath)
    {
        if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
            return null;

        var fileName = UniqueName(sessionDir, baseName, extension);
        var destination = Path.Combine(sessionDir, fileName);
        File.Copy(sourcePath, destination, overwrite: false);
        return fileName;
    }

    private static string UniqueName(string directory, string baseName, string extension)
    {
        var candidate = baseName + extension;
        var path = Path.Combine(directory, candidate);
        var suffix = 2;
        while (File.Exists(path))
        {
            candidate = $"{baseName}_{suffix}{extension}";
            path = Path.Combine(directory, candidate);
            suffix++;
        }

        return candidate;
    }

    private static string SanitizeFolderName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return string.Empty;

        var trimmed = name.Trim();
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(trimmed.Length);
        foreach (var ch in trimmed)
            sb.Append(Array.IndexOf(invalid, ch) >= 0 ? '_' : ch);

        var cleaned = sb.ToString().Trim().Trim('_');
        const int maxLength = 80;
        if (cleaned.Length > maxLength)
            cleaned = cleaned[..maxLength].TrimEnd();

        return cleaned;
    }

    private static string UniqueDirectoryName(string root, string baseName)
    {
        var candidate = baseName;
        var path = Path.Combine(root, candidate);
        var suffix = 2;
        while (Directory.Exists(path))
        {
            candidate = $"{baseName}_{suffix}";
            path = Path.Combine(root, candidate);
            suffix++;
        }

        return candidate;
    }
}
