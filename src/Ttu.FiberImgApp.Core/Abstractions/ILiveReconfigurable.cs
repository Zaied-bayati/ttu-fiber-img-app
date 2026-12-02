namespace Ttu.FiberImgApp.Core.Abstractions;

/// <summary>
/// A device whose saved settings can be applied while the app is running, so Settings → Save takes effect
/// without restarting (including switching between the simulator and the real hardware).
/// </summary>
public interface ILiveReconfigurable
{
    /// <summary>
    /// Applies the current settings. Switches between simulator and hardware if that setting changed, and when
    /// <paramref name="reconnect"/> is true, reconnects a connected device whose connection settings changed.
    /// </summary>
    /// <returns>A short description of what changed, or null when nothing needed doing.</returns>
    Task<string?> ApplySettingsAsync(bool reconnect = true, CancellationToken cancellationToken = default);
}
