using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Options;
using Ttu.FiberImgApp.Core.Abstractions;
using Ttu.FiberImgApp.Core.Configuration;
using Microsoft.UI.Dispatching;
using Ttu.FiberImgApp.Infrastructure;
using Ttu.FiberImgApp.Infrastructure.Sampling;

namespace Ttu.FiberImgApp.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly IThorlabsClient _stage;
    private readonly ICameraService _camera;
    private readonly IZenClient _zen;
    private readonly AppSettingsState _settings;
    private readonly ThorlabsOptions _thorlabsOptions;
    private readonly CaptureOptions _captureOptions;
    private readonly ZenOptions _zenOptions;
    private readonly IActivityLog _log;
    private readonly IReadOnlyList<ILiveReconfigurable> _devices;
    private readonly HardwareRunGuard _guard;
    private readonly DispatcherQueue? _dispatcher;

    private const string RunInProgressMessage =
        "A sampling run is in progress. Camera and stage controls are locked until it finishes (Cancel it on the Capture page if needed).";

    public SettingsViewModel(
        IThorlabsClient stage,
        ICameraService camera,
        IZenClient zen,
        AppSettingsState settings,
        IOptions<ThorlabsOptions> thorlabsOptions,
        IOptions<CaptureOptions> captureOptions,
        IOptions<ZenOptions> zenOptions,
        IActivityLog log,
        IEnumerable<ILiveReconfigurable> devices,
        HardwareRunGuard guard)
    {
        _stage = stage;
        _camera = camera;
        _zen = zen;
        _settings = settings;
        _thorlabsOptions = thorlabsOptions.Value;
        _captureOptions = captureOptions.Value;
        _zenOptions = zenOptions.Value;
        _log = log;
        _devices = devices.ToList();
        _guard = guard;
        _dispatcher = DispatcherQueue.GetForCurrentThread();
        _guard.RunStateChanged += (_, _) => OnUi(UpdateLock);
        _settings.LoadFrom(_thorlabsOptions, _captureOptions);
        LoadFromState();
        StageStatus = _stage.Status;
        CameraStatus = _camera.Status;
        UpdateLock();
    }

    /// <summary>False while a sampling run is using the camera and stage: their controls are disabled meanwhile.</summary>
    [ObservableProperty]
    public partial bool HardwareUnlocked { get; set; } = true;

    [ObservableProperty]
    public partial bool IsRunActive { get; set; }

    [ObservableProperty]
    public partial bool AutoConnectOnStartup { get; set; } = true;

    /// <summary>Called each time the Settings page is shown, so the status lines and the lock are current.</summary>
    public void Refresh()
    {
        StageStatus = _stage.Status;
        CameraStatus = _camera.Status;
        UpdateLock();
    }

    private void UpdateLock()
    {
        IsRunActive = _guard.IsRunActive;
        HardwareUnlocked = !IsRunActive;
    }

    private void OnUi(Action action)
    {
        if (_dispatcher is null || _dispatcher.HasThreadAccess)
            action();
        else
            _dispatcher.TryEnqueue(() => action());
    }

    /// <summary>True (and shows why) when a run is using the hardware, so a button must not touch it.</summary>
    private bool BlockedByRun()
    {
        if (!_guard.IsRunActive)
            return false;
        Message = RunInProgressMessage;
        return true;
    }

    [ObservableProperty]
    public partial bool UseSimulator { get; set; }

    [ObservableProperty]
    public partial string SerialNumber { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double Channel { get; set; } = 1;

    [ObservableProperty]
    public partial double MinMm { get; set; }

    [ObservableProperty]
    public partial double MaxMm { get; set; }

    [ObservableProperty]
    public partial double VelocityMmPerSec { get; set; }

    [ObservableProperty]
    public partial double AccelerationMmPerSec2 { get; set; }

    [ObservableProperty]
    public partial double JogStepMm { get; set; }

    [ObservableProperty]
    public partial string SessionsRootPath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double GoToMm { get; set; }

    [ObservableProperty]
    public partial string StageStatus { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CameraStatus { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Message { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial bool ZenUseSimulator { get; set; } = true;

    [ObservableProperty]
    public partial string ZenHost { get; set; } = "localhost";

    [ObservableProperty]
    public partial double ZenPort { get; set; } = 5002;

    [ObservableProperty]
    public partial string ZenExperimentName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ZenApiToken { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ZenCertificatePath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool ZenAllowUntrustedCertificate { get; set; }

    [ObservableProperty]
    public partial bool ZenStreamAllChannels { get; set; } = true;

    [ObservableProperty]
    public partial double ZenChannelIndex { get; set; } = 1;

    [ObservableProperty]
    public partial string ZenProbeResult { get; set; } = string.Empty;

    public bool ZenChannelPinned => !ZenStreamAllChannels;

    partial void OnZenStreamAllChannelsChanged(bool value) => OnPropertyChanged(nameof(ZenChannelPinned));

    private void LoadFromState()
    {
        UseSimulator = _settings.UseSimulator;
        SerialNumber = _settings.SerialNumber;
        Channel = _settings.Channel;
        MinMm = _settings.MinMm;
        MaxMm = _settings.MaxMm;
        VelocityMmPerSec = _settings.VelocityMmPerSec;
        AccelerationMmPerSec2 = _settings.AccelerationMmPerSec2;
        JogStepMm = _settings.JogStepMm;
        SessionsRootPath = string.IsNullOrWhiteSpace(_settings.SessionsRootPath)
            ? AppSettingsState.GetDefaultSessionsRoot()
            : _settings.SessionsRootPath;
        GoToMm = _settings.MinMm;
        AutoConnectOnStartup = _settings.AutoConnectOnStartup;

        ZenUseSimulator = _zenOptions.UseSimulator;
        ZenHost = _zenOptions.Host;
        ZenPort = _zenOptions.Port;
        ZenExperimentName = _zenOptions.ExperimentName;
        ZenApiToken = _zenOptions.ApiToken;
        ZenCertificatePath = _zenOptions.CertificatePath;
        ZenAllowUntrustedCertificate = _zenOptions.AllowUntrustedCertificate;
        ZenStreamAllChannels = _zenOptions.StreamAllChannels;
        ZenChannelIndex = _zenOptions.ChannelIndex;

    }

    private void PushToState() => PushToState(Snapshot());

    /// <summary>Makes <paramref name="s"/> the live settings (used by the camera, the stage and saving).</summary>
    private void PushToState(FormValues s)
    {
        _settings.UseSimulator = s.UseSimulator;
        _settings.SerialNumber = s.SerialNumber;
        _settings.Channel = s.Channel;
        _settings.MinMm = s.MinMm;
        _settings.MaxMm = s.MaxMm;
        _settings.VelocityMmPerSec = s.VelocityMmPerSec;
        _settings.AccelerationMmPerSec2 = s.AccelerationMmPerSec2;
        _settings.JogStepMm = s.JogStepMm;
        _settings.SessionsRootPath = s.SessionsRootPath;
        _settings.AutoConnectOnStartup = s.AutoConnectOnStartup;
        _settings.CopyTo(_thorlabsOptions, _captureOptions);

        _zenOptions.UseSimulator = s.ZenUseSimulator;
        _zenOptions.Host = s.ZenHost;
        _zenOptions.Port = s.ZenPort;
        _zenOptions.ExperimentName = s.ZenExperimentName;
        _zenOptions.ApiToken = s.ZenApiToken;
        _zenOptions.CertificatePath = s.ZenCertificatePath;
        _zenOptions.AllowUntrustedCertificate = s.ZenAllowUntrustedCertificate;
        _zenOptions.StreamAllChannels = s.ZenStreamAllChannels;
        _zenOptions.ChannelIndex = s.ZenChannelIndex;
    }

    /// <summary>What is on the form right now, so a save applies exactly what was saved even if editing continues.</summary>
    private FormValues Snapshot() => new(
        UseSimulator, SerialNumber, (int)Math.Round(Channel), MinMm, MaxMm, VelocityMmPerSec, AccelerationMmPerSec2,
        JogStepMm, SessionsRootPath, AutoConnectOnStartup,
        ZenUseSimulator, ZenHost, (int)Math.Round(ZenPort), ZenExperimentName, ZenApiToken, ZenCertificatePath,
        ZenAllowUntrustedCertificate, ZenStreamAllChannels, (int)Math.Round(ZenChannelIndex));

    private sealed record FormValues(
        bool UseSimulator,
        string SerialNumber,
        int Channel,
        double MinMm,
        double MaxMm,
        double VelocityMmPerSec,
        double AccelerationMmPerSec2,
        double JogStepMm,
        string SessionsRootPath,
        bool AutoConnectOnStartup,
        bool ZenUseSimulator,
        string ZenHost,
        int ZenPort,
        string ZenExperimentName,
        string ZenApiToken,
        string ZenCertificatePath,
        bool ZenAllowUntrustedCertificate,
        bool ZenStreamAllChannels,
        int ZenChannelIndex);

    [RelayCommand]
    private async Task SaveAsync()
    {
        IsBusy = true;
        try
        {
            var saved = Snapshot();
            await WriteLocalSettingsFileAsync();

            // During a run the hardware is busy: keep exactly what was saved and apply it as soon as the run finishes.
            var result = await _guard.ApplyNowOrAfterRunAsync(() => ApplyToDevicesAsync(saved));
            Message = result.Deferred
                ? "Settings saved. A sampling run is in progress, so they will be applied automatically as soon as it finishes."
                : string.IsNullOrWhiteSpace(result.Message)
                    ? "Settings saved and applied."
                    : "Settings saved and applied. " + result.Message;
            _log.Write("settings", Message);
        }
        catch (Exception ex)
        {
            Message = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }

        StageStatus = _stage.Status;
        CameraStatus = _camera.Status;
    }

    /// <summary>
    /// Makes the saved settings live: switches simulator / hardware and reconnects anything whose connection settings
    /// changed. Never runs during a sampling run (see <see cref="HardwareRunGuard"/>).
    /// </summary>
    private async Task<string> ApplyToDevicesAsync(FormValues saved)
    {
        PushToState(saved);
        var changes = new List<string>();
        foreach (var device in _devices)
        {
            try
            {
                if (await device.ApplySettingsAsync() is { Length: > 0 } change)
                    changes.Add(change);
            }
            catch (Exception ex)
            {
                changes.Add($"Could not apply a change: {ex.Message}");
            }
        }

        await _stage.ApplyMotionParametersAsync(_settings.VelocityMmPerSec, _settings.AccelerationMmPerSec2);
        OnUi(Refresh);
        return string.Join(" ", changes);
    }

    [RelayCommand]
    private async Task ConnectAsync()
    {
        if (BlockedByRun()) return;
        PushToState();
        IsBusy = true;
        Message = string.Empty;
        _log.Write("settings", "Connect stage...");
        try
        {
            if (_stage is ILiveReconfigurable stage)
                await stage.ApplySettingsAsync(reconnect: false);
            await _stage.ApplyMotionParametersAsync(VelocityMmPerSec, AccelerationMmPerSec2);
            var ok = await _stage.ConnectAsync();
            Message = ok ? "Stage connected." : "Stage connect failed — see status.";
            _log.Write("settings", $"{Message} | {_stage.Status}");
        }
        catch (Exception ex)
        {
            Message = ex.Message;
        }
        finally
        {
            IsBusy = false;
            StageStatus = _stage.Status;
        }
    }

    [RelayCommand]
    private async Task DisconnectAsync()
    {
        if (BlockedByRun()) return;
        await _stage.DisconnectAsync();
        StageStatus = _stage.Status;
        Message = "Stage disconnected.";
    }

    [RelayCommand]
    private async Task ConnectCameraAsync()
    {
        if (BlockedByRun()) return;
        PushToState();
        IsBusy = true;
        _log.Write("settings", "Connect camera...");
        try
        {
            if (_camera is ILiveReconfigurable camera)
                await camera.ApplySettingsAsync(reconnect: false);
            var ok = await _camera.ConnectAsync();
            Message = ok ? "Camera connected." : "Camera connect failed — check the ZEN settings above.";
            _log.Write("settings", $"{Message} | {_camera.Status}");
        }
        catch (Exception ex)
        {
            Message = ex.Message;
        }
        finally
        {
            IsBusy = false;
            CameraStatus = _camera.Status;
        }
    }

    [RelayCommand]
    private async Task DetectStreamChannelAsync()
    {
        if (BlockedByRun()) return;
        PushToState();
        IsBusy = true;
        ZenProbeResult = "Starting the experiment like the Zeiss sample and listening to the pixel stream for about 20 seconds...";
        try
        {
            if (_camera is ILiveReconfigurable camera)
                await camera.ApplySettingsAsync(reconnect: false);
            if (!_camera.IsConnected && !await _camera.ConnectAsync())
            {
                ZenProbeResult = $"Connect the camera first. {_camera.Status}";
                return;
            }

            var result = await _zen.ProbeStreamAsync(TimeSpan.FromSeconds(20));
            ZenProbeResult = result.Summary;
            _log.Write("settings", "Detect stream channel finished.");
        }
        catch (Exception ex)
        {
            ZenProbeResult = $"Detect stream channel failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
            CameraStatus = _camera.Status;
        }
    }

    [RelayCommand]
    private async Task DisconnectCameraAsync()
    {
        if (BlockedByRun()) return;
        await _camera.DisconnectAsync();
        CameraStatus = _camera.Status;
        Message = "Camera disconnected.";
    }

    [RelayCommand]
    private async Task HomeAsync()
    {
        if (BlockedByRun()) return;
        IsBusy = true;
        try
        {
            await _stage.HomeAsync();
            Message = $"Homed to {_stage.PositionMm:0.###} mm";
        }
        catch (Exception ex)
        {
            Message = ex.Message;
        }
        finally
        {
            IsBusy = false;
            StageStatus = _stage.Status;
        }
    }

    [RelayCommand]
    private async Task StopAsync()
    {
        await _stage.StopAsync();
        Message = "Stop requested.";
        StageStatus = _stage.Status;
    }

    [RelayCommand]
    private async Task JogAsync(string? direction)
    {
        if (BlockedByRun()) return;
        PushToState();
        var delta = string.Equals(direction, "-", StringComparison.Ordinal) ? -JogStepMm : JogStepMm;
        var target = Math.Clamp(_stage.PositionMm + delta, MinMm, MaxMm);
        await MoveToAsync(target);
    }

    [RelayCommand]
    private async Task GoToAsync()
    {
        if (BlockedByRun()) return;
        PushToState();
        await MoveToAsync(Math.Clamp(GoToMm, MinMm, MaxMm));
    }

    private async Task MoveToAsync(double mm)
    {
        IsBusy = true;
        Message = string.Empty;
        try
        {
            await _stage.ApplyMotionParametersAsync(VelocityMmPerSec, AccelerationMmPerSec2);
            await _stage.MoveAbsoluteAsync(mm);
            Message = $"At {_stage.PositionMm:0.###} mm";
        }
        catch (Exception ex)
        {
            Message = ex.Message;
        }
        finally
        {
            IsBusy = false;
            StageStatus = _stage.Status;
        }
    }

    /// <summary>
    /// Writes what is on the form to appsettings.Local.json. It does not change the live settings, so it is safe
    /// during a sampling run; <see cref="ApplyToDevicesAsync"/> makes them live.
    /// </summary>
    public async Task WriteLocalSettingsFileAsync()
    {
        var dir = DependencyInjection.GetAppDataDirectory();
        var path = Path.Combine(dir, "appsettings.Local.json");
        var doc = new
        {
            Zen = new
            {
                UseSimulator = ZenUseSimulator,
                Host = ZenHost,
                Port = (int)Math.Round(ZenPort),
                ApiToken = ZenApiToken,
                ExperimentName = ZenExperimentName,
                CertificatePath = ZenCertificatePath,
                StreamAllChannels = ZenStreamAllChannels,
                ChannelIndex = (int)Math.Round(ZenChannelIndex),
                AllowUntrustedCertificate = ZenAllowUntrustedCertificate,
            },
            Thorlabs = new
            {
                UseSimulator,
                SerialNumber,
                Channel = (int)Math.Round(Channel),
                MinMm,
                MaxMm,
                VelocityMmPerSec,
                AccelerationMmPerSec2,
                JogStepMm
            },
            Capture = new
            {
                SessionsRootPath,
                AutoConnectOnStartup
            }
        };

        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(doc, new JsonSerializerOptions { WriteIndented = true }));
    }
}