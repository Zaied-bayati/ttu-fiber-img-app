using Ttu.FiberImgApp.Core.Models;

namespace Ttu.FiberImgApp.Core.Abstractions;

public interface ISessionExportService
{
    /// <summary>
    /// Saves the session under a folder derived from <paramref name="customName"/> when it sanitizes to a
    /// non-empty value, otherwise falls back to the default timestamp-based name. Collisions are resolved
    /// with a numeric suffix rather than throwing.
    /// </summary>
    /// <param name="imageName">
    /// Base name for the image files, saved as <c>name_1</c>, <c>name_2</c>, … in capture order. When blank, the
    /// folder name is used.
    /// </param>
    Task<string> SaveSessionAsync(
        SamplingSession session,
        string? customName = null,
        string? imageName = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes the working files a run left behind (the CZI ZEN wrote into its image folder, and the TIFF/BMP written
    /// next to it) for every image in <paramref name="session"/>. Only files this app created are touched.
    /// </summary>
    /// <returns>How many files were deleted.</returns>
    int DeleteWorkingFiles(SamplingSession session);
}