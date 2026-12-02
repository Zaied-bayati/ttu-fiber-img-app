namespace Ttu.FiberImgApp.Infrastructure.Sampling;

/// <summary>Checks that a sampling run will fit on disk before it starts.</summary>
public static class DiskSpace
{
    /// <summary>A full Axiocam 820 frame is about 41 MB; CZI + TIFF + BMP + PNG come to roughly this per image.</summary>
    public const long DefaultBytesPerImage = 120L * 1024 * 1024;

    /// <summary>Extra room to leave free after a run, so Windows and ZEN are never starved.</summary>
    public const long SafetyMarginBytes = 2L * 1024 * 1024 * 1024;

    public static long? FreeBytes(string path)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(path));
            return string.IsNullOrEmpty(root) ? null : new DriveInfo(root).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// Bytes a run needs on each drive: the images are written once into ZEN's image folder while sampling and once
    /// more into the session folder when saved, so both drives need room (twice the room when they are the same drive).
    /// </summary>
    public static IReadOnlyDictionary<string, long> Requirements(
        int imageCount,
        long bytesPerImage,
        string sessionsFolder,
        string? zenImageFolder)
    {
        var perRun = Math.Max(1, imageCount) * Math.Max(1, bytesPerImage);
        var needs = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        Add(sessionsFolder);
        if (!string.IsNullOrWhiteSpace(zenImageFolder))
            Add(zenImageFolder);
        return needs;

        void Add(string folder)
        {
            string? root;
            try { root = Path.GetPathRoot(Path.GetFullPath(folder)); }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return; }
            if (string.IsNullOrEmpty(root))
                return;
            needs[root] = needs.TryGetValue(root, out var existing) ? existing + perRun : perRun;
        }
    }

    public static string Gb(long bytes) => $"{bytes / (1024.0 * 1024 * 1024):0.0} GB";
}
