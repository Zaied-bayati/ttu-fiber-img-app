using System.Text.Json;

namespace Ttu.FiberImgApp.Infrastructure.Sampling;

/// <summary>
/// Small things the Capture page remembers between launches: the last session folder and image names (used to suggest
/// the next ones) and the last "How many images?" value. Stored in ui-state.json next to the app's local settings.
/// A missing or damaged file just means starting from the defaults.
/// </summary>
public sealed class UiStateStore
{
    private readonly string _path;
    private readonly object _gate = new();

    public UiStateStore()
        : this(Path.Combine(DependencyInjection.GetAppDataDirectory(), "ui-state.json"))
    {
    }

    public UiStateStore(string path)
    {
        _path = path;
        Load();
    }

    public string LastFolderName { get; set; } = string.Empty;
    public string LastImageName { get; set; } = string.Empty;
    public int ImageCount { get; set; } = 10;

    public void Save()
    {
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                var data = new Data(LastFolderName, LastImageName, ImageCount);
                File.WriteAllText(_path, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Remembering names is a convenience; never let it break saving a session.
            }
        }
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_path))
                return;
            var data = JsonSerializer.Deserialize<Data>(File.ReadAllText(_path));
            if (data is null)
                return;
            LastFolderName = data.LastFolderName ?? string.Empty;
            LastImageName = data.LastImageName ?? string.Empty;
            if (data.ImageCount is >= 2 and <= 500)
                ImageCount = data.ImageCount;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Start from the defaults.
        }
    }

    private sealed record Data(string? LastFolderName, string? LastImageName, int ImageCount);
}
