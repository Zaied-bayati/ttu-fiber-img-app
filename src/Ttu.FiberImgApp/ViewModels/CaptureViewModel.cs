using System.Collections.ObjectModel;
using System.Runtime.InteropServices.WindowsRuntime;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Options;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Ttu.FiberImgApp.Core.Abstractions;
using Ttu.FiberImgApp.Core.Configuration;
using Ttu.FiberImgApp.Core.Imaging;
using Ttu.FiberImgApp.Core.Models;
using Ttu.FiberImgApp.Core.Sampling;
using Ttu.FiberImgApp.Infrastructure.Sampling;
using Ttu.FiberImgApp.Windows;
using Windows.Storage.Streams;

namespace Ttu.FiberImgApp.ViewModels;

public partial class CaptureViewModel : ObservableObject
{
    private readonly ICameraService _camera;
    private readonly IThorlabsClient _stage;
    private readonly ISamplingService _sampling;
    private readonly ISessionExportService _export;
    private readonly AppSettingsState _settings;
    private readonly IActivityLog _log;
    private readonly DispatcherQueue _dispatcher;
    private readonly DispatcherQueueTimer _positionTimer;
    private CancellationTokenSource? _runCts;
    private readonly object _previewGate = new();
    private WriteableBitmap? _liveBitmap;
    private FullscreenImageWindow? _liveFullscreen;
    private CameraFrame? _pendingFrame;
    private int _previewBusy;
    private bool _subscribed;
    private int _positionPollInFlight;
    private int _samplingRun;
    private readonly HardwareRunGuard _guard;
    private readonly UiStateStore _uiState;
    private bool _sessionSaved;
    private bool _autoConnectDone;
    private long _bytesPerImage = DiskSpace.DefaultBytesPerImage;
    private string? _zenImageFolder;

    public CaptureViewModel(
        ICameraService camera,
        IThorlabsClient stage,
        ISamplingService sampling,
        ISessionExportService export,
        AppSettingsState settings,
        IOptions<ThorlabsOptions> thorlabsOptions,
        IOptions<CaptureOptions> captureOptions,
        IActivityLog log,
        HardwareRunGuard guard,
        UiStateStore uiState)
    {
        _camera = camera;
        _stage = stage;
        _sampling = sampling;
        _export = export;
        _settings = settings;
        _log = log;
        _guard = guard;
        _uiState = uiState;
        _dispatcher = DispatcherQueue.GetForCurrentThread();
        _settings.LoadFrom(thorlabsOptions.Value, captureOptions.Value);
        ImageCount = _uiState.ImageCount;
        _guard.DeferredSettingsApplied += (_, message) => _dispatcher.TryEnqueue(() =>
        {
            BannerMessage = message;
            RefreshStatus();
        });
        EnsureFrameSubscription();
        RefreshStatus();

        _positionTimer = _dispatcher.CreateTimer();
        _positionTimer.Interval = TimeSpan.FromMilliseconds(200);
        _positionTimer.IsRepeating = true;
        _positionTimer.Tick += OnPositionTimerTick;
        _positionTimer.Start();
    }

    public ObservableCollection<ReviewImageItem> ReviewImages { get; } = new();

    [ObservableProperty]
    public partial ImageSource? PreviewImage { get; set; }

    [ObservableProperty]
    public partial string StageStatus { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StagePositionDisplay { get; set; } = "NRT100: —";

    [ObservableProperty]
    public partial string CameraStatus { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ProgressMessage { get; set; } = "Ready when you are.";

    [ObservableProperty]
    public partial string BannerMessage { get; set; } = string.Empty;

    public bool HasBanner => !string.IsNullOrWhiteSpace(BannerMessage);

    public bool CanBeginSampling => !IsBusy && !IsReturningStage;

    partial void OnBannerMessageChanged(string value) => OnPropertyChanged(nameof(HasBanner));

    partial void OnIsBusyChanged(bool value) => OnPropertyChanged(nameof(CanBeginSampling));

    partial void OnIsReturningStageChanged(bool value) => OnPropertyChanged(nameof(CanBeginSampling));

    /// <summary>True while the stage drives back to the start position after a run.</summary>
    [ObservableProperty]
    public partial bool IsReturningStage { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial bool IsReviewVisible { get; set; }

    [ObservableProperty]
    public partial bool IsLive { get; set; }

    [ObservableProperty]
    public partial bool ShowPlaceholderOverlay { get; set; } = true;

    [ObservableProperty]
    public partial double ImageCount { get; set; } = 10;

    [ObservableProperty]
    public partial string SpacingSummary { get; set; } = string.Empty;

    public SamplingSession? CurrentSession { get; private set; }

    /// <summary>True when the review holds images that have not been saved yet.</summary>
    public bool HasUnsavedImages => CurrentSession is not null && !_sessionSaved && ReviewImages.Count > 0;

    /// <summary>
    /// Asked before Begin Sampling replaces unsaved images; the page answers with a dialog (save first / discard /
    /// cancel). Returns true to go ahead with the new run.
    /// </summary>
    public Func<int, Task<bool>>? ConfirmReplaceUnsavedAsync { get; set; }

    /// <summary>Message shown when a button would touch the hardware while a run is using it.</summary>
    private const string RunInProgressMessage = "Sampling is running. Wait for it to finish, or press Cancel.";

    partial void OnImageCountChanged(double value) => UpdateSpacingSummary();

    private void Trace(string message) => _log.Write("capture", message);

    private void EnsureFrameSubscription()
    {
        if (_subscribed) return;
        _camera.FrameReceived += OnFrameReceived;
        _subscribed = true;
    }

    public void RefreshStatus()
    {
        StageStatus = _stage.Status;
        CameraStatus = _camera.Status;
        IsLive = _camera.IsLive;
        ShowPlaceholderOverlay = !_camera.IsLive && PreviewImage is null;
        UpdateStagePositionDisplay();
        UpdateSpacingSummary();
    }

    private void UpdateStagePositionDisplay()
    {
        StagePositionDisplay = _stage.IsConnected
            ? $"NRT100: {_stage.PositionMm:0.###} mm"
            : "NRT100: —";
    }

    private async void OnPositionTimerTick(DispatcherQueueTimer sender, object args)
    {
        if (Interlocked.CompareExchange(ref _positionPollInFlight, 1, 0) != 0)
            return;

        try
        {
            if (_stage.IsConnected)
            {
                await _stage.RefreshPositionAsync().ConfigureAwait(true);
            }

            UpdateStagePositionDisplay();
            StageStatus = _stage.Status;
        }
        catch
        {
            // Keep last known display; transient XA reads should not surface as banners.
        }
        finally
        {
            Interlocked.Exchange(ref _positionPollInFlight, 0);
        }
    }

    private void UpdateSpacingSummary()
    {
        try
        {
            var count = Math.Max(2, (int)Math.Round(ImageCount));
            var positions = SamplingCalculator.ComputePositions(_settings.MinMm, _settings.MaxMm, count);
            var step = positions.Count > 1 ? positions[1] - positions[0] : 0;
            SpacingSummary =
                $"Will take {count} images from {_settings.MinMm:0.###} to {_settings.MaxMm:0.###} mm " +
                $"(about {step:0.###} mm apart).";
        }
        catch (Exception ex)
        {
            SpacingSummary = ex.Message;
        }
    }

    [RelayCommand]
    private async Task ConnectCameraAsync()
    {
        if (_guard.IsRunActive)
        {
            BannerMessage = RunInProgressMessage;
            return;
        }

        BannerMessage = string.Empty;
        IsBusy = true;
        Trace("Connect camera...");
        try
        {
            var ok = await _camera.ConnectAsync();
            Trace(_camera.Status);
            BannerMessage = ok ? "Camera connected." : "Camera connect failed. Check Settings (ZEN).";
            if (!ok) Trace("Camera connect failed.");
        }
        catch (Exception ex)
        {
            BannerMessage = ex.Message;
            Trace($"Camera connect error: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
            RefreshStatus();
        }
    }

    [RelayCommand]
    private async Task StartLiveAsync()
    {
        if (_guard.IsRunActive)
        {
            BannerMessage = RunInProgressMessage;
            return;
        }

        BannerMessage = string.Empty;
        IsBusy = true;
        Trace("Start live...");
        try
        {
            if (!_camera.IsConnected)
            {
                Trace("Camera not connected; connecting first...");
                var ok = await _camera.ConnectAsync();
                Trace(_camera.Status);
                if (!ok)
                {
                    BannerMessage = "Could not connect camera.";
                    Trace("Camera connect failed before live.");
                    return;
                }
            }

            await _camera.StartLiveAsync();
            Trace(_camera.Status);
            ShowPlaceholderOverlay = false;

            // StartLive can succeed while the pixel stream never delivers frames.
            if (PreviewImage is null)
            {
                for (var i = 0; i < 20 && PreviewImage is null; i++)
                {
                    await Task.Delay(100);
                    CameraStatus = _camera.Status; // keep the status text live during the wait, not just after
                }

                if (PreviewImage is null)
                {
                    BannerMessage =
                        string.IsNullOrWhiteSpace(_camera.Status)
                            ? "Live started but no image yet. Check Activity log / stop Live in ZEN first."
                            : _camera.Status;
                    Trace($"No preview frame after Start live. Status={_camera.Status}");
                }
            }
        }
        catch (Exception ex)
        {
            BannerMessage = ex.Message;
            Trace($"Start live error: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
            RefreshStatus();
        }
    }

    [RelayCommand]
    private async Task StopLiveAsync()
    {
        try
        {
            Trace("Stop live...");
            await _camera.StopLiveAsync();
            Trace(_camera.Status);
        }
        catch (Exception ex)
        {
            BannerMessage = ex.Message;
            Trace($"Stop live error: {ex.Message}");
        }
        finally
        {
            RefreshStatus();
        }
    }

    [RelayCommand]
    private async Task LoadPreviewAsync()
    {
        try
        {
            if (!_camera.IsConnected)
                await _camera.ConnectAsync();

            if (_camera.IsLive)
            {
                ShowPlaceholderOverlay = false;
                return;
            }

            var bytes = await _camera.GetPreviewFrameAsync();
            PreviewImage = await ToBitmapAsync(bytes);
            ShowPlaceholderOverlay = false;
            CameraStatus = _camera.Status;
        }
        catch
        {
            // Simulator needs Start Live first for continuous frames; ignore cold start.
        }
    }

    [RelayCommand]
    private void OpenLiveFullscreen()
    {
        if (PreviewImage is null)
        {
            BannerMessage = "No live image yet. Start live first.";
            return;
        }

        _liveFullscreen ??= new FullscreenImageWindow();
        _liveFullscreen.SetTitle("Live camera");
        _liveFullscreen.SetImageSource(PreviewImage);
        _liveFullscreen.Activate();
        _liveFullscreen.Closed += (_, _) => _liveFullscreen = null;
    }

    [RelayCommand]
    private void OpenReviewFullscreen(ReviewImageItem? item)
    {
        if (item is null) return;
        var window = new FullscreenImageWindow();
        window.SetTitle(item.Caption);
        window.SetImageSource(item.Thumbnail);
        window.Activate();
    }

    [RelayCommand]
    private async Task ConnectStageAsync()
    {
        if (_guard.IsRunActive)
        {
            BannerMessage = RunInProgressMessage;
            return;
        }

        BannerMessage = string.Empty;
        IsBusy = true;
        await Task.Yield();
        Trace("Connect stage...");
        try
        {
            await _stage.ApplyMotionParametersAsync(_settings.VelocityMmPerSec, _settings.AccelerationMmPerSec2).ConfigureAwait(true);
            var ok = await _stage.ConnectAsync().ConfigureAwait(true);
            Trace(_stage.Status);
            BannerMessage = ok ? "Stage connected." : "Could not connect. Check Settings / simulator.";
            if (!ok) Trace("Stage connect failed.");
        }
        catch (Exception ex)
        {
            BannerMessage = ex.Message;
            Trace($"Stage connect error: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
            RefreshStatus();
        }
    }

    [RelayCommand]
    private async Task HomeStageAsync()
    {
        if (_guard.IsRunActive)
        {
            BannerMessage = RunInProgressMessage;
            return;
        }

        BannerMessage = string.Empty;
        IsBusy = true;
        await Task.Yield();
        Trace("Home stage...");
        try
        {
            await _stage.HomeAsync().ConfigureAwait(true);
            ProgressMessage = $"Homed. Position {_stage.PositionMm:0.###} mm";
            Trace(ProgressMessage);
        }
        catch (Exception ex)
        {
            BannerMessage = ex.Message;
            Trace($"Home error: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
            RefreshStatus();
        }
    }

    [RelayCommand]
    private async Task BeginSamplingAsync()
    {
        BannerMessage = string.Empty;
        if (HasUnsavedImages && ConfirmReplaceUnsavedAsync is { } confirm && !await confirm(ReviewImages.Count))
            return;

        if (!_stage.IsConnected)
        {
            BannerMessage = "Connect the stage first (button above or Settings).";
            return;
        }

        if (!_camera.IsConnected)
        {
            var ok = await _camera.ConnectAsync();
            if (!ok)
            {
                BannerMessage = "Connect the camera first.";
                return;
            }
        }

        var count = Math.Max(2, (int)Math.Round(ImageCount));
        if (!HasRoomFor(count))
            return;

        if (Interlocked.CompareExchange(ref _samplingRun, 1, 0) != 0)
            return;

        var run = _guard.TryBeginRun();
        if (run is null)
        {
            Interlocked.Exchange(ref _samplingRun, 0);
            BannerMessage = "Saved settings are being applied to the camera and stage. Try again in a moment.";
            return;
        }

        _uiState.ImageCount = count;
        _uiState.Save();
        IsBusy = true;
        await Task.Yield();
        IsReviewVisible = false;
        ReviewImages.Clear();
        CurrentSession = null;
        _sessionSaved = false;
        Trace($"Begin sampling ({count} images, {_settings.MinMm:0.###}-{_settings.MaxMm:0.###} mm)...");
        _runCts = new CancellationTokenSource();
        var progress = new Progress<SamplingProgress>(p =>
        {
            ProgressMessage = p.Message;
            Trace(p.Message);
            RefreshStatus();
        });

        try
        {
            await _stage.ApplyMotionParametersAsync(_settings.VelocityMmPerSec, _settings.AccelerationMmPerSec2).ConfigureAwait(true);
            CurrentSession = await _sampling.RunAsync(
                count,
                _settings.MinMm,
                _settings.MaxMm,
                progress,
                _runCts.Token).ConfigureAwait(true);

            await ShowReviewAsync(CurrentSession).ConfigureAwait(true);
            ProgressMessage = $"Done — {CurrentSession.Images.Count} images. Double-click a tile to fullscreen.";
            await ReturnStageToStartAsync(CurrentSession.Images.Count, _runCts.Token).ConfigureAwait(true);
        }
        catch (SamplingIncompleteException ex)
        {
            CurrentSession = ex.Session;
            await ShowReviewAsync(ex.Session).ConfigureAwait(true);
            if (ex.InnerException is not OperationCanceledException)
                BannerMessage = ex.InnerException?.Message ?? ex.Message;
            ProgressMessage =
                $"{ex.Message} Double-click a tile to fullscreen — you can still save what was captured.";
        }
        catch (OperationCanceledException)
        {
            ProgressMessage = "Sampling cancelled.";
            Trace("Sampling cancelled.");
        }
        catch (Exception ex)
        {
            BannerMessage = ex.Message;
            ProgressMessage = "Sampling stopped due to an error.";
            Trace($"Sampling error: {ex.Message}");
        }
        finally
        {
            run.Dispose(); // settings saved during the run are applied now
            Interlocked.Exchange(ref _samplingRun, 0);
            IsBusy = false;
            RefreshStatus();
        }
    }

    /// <summary>
    /// Refuses to start a run that will not fit on disk, and warns when space is getting low. Images are written once
    /// into ZEN's image folder while sampling and again into the session folder when saved.
    /// </summary>
    private bool HasRoomFor(int imageCount)
    {
        var needs = DiskSpace.Requirements(imageCount, _bytesPerImage, _settings.EffectiveSessionsRoot, _zenImageFolder);
        string? warning = null;
        foreach (var (drive, needed) in needs)
        {
            if (DiskSpace.FreeBytes(drive) is not { } free)
                continue;

            if (free < needed + DiskSpace.SafetyMarginBytes)
            {
                BannerMessage =
                    $"Not enough disk space on {drive}: {DiskSpace.Gb(free)} free, and this run needs about {DiskSpace.Gb(needed)}. " +
                    "Free up space or take fewer images.";
                Trace(BannerMessage);
                return false;
            }

            if (free < (needed * 5) + (10L * 1024 * 1024 * 1024))
                warning = $"Disk space is getting low on {drive}: {DiskSpace.Gb(free)} free.";
        }

        if (warning is not null)
        {
            BannerMessage = warning;
            Trace(warning);
        }

        return true;
    }

    /// <summary>
    /// After a completed run, drives the stage back to the start of the travel range (the minimum, normally 0 mm) so
    /// the next sample can begin straight away. The review images are already shown and can be saved meanwhile.
    /// </summary>
    private async Task ReturnStageToStartAsync(int imageCount, CancellationToken token)
    {
        var start = _settings.MinMm;
        IsReturningStage = true;
        ProgressMessage = $"Done — {imageCount} images. Returning the stage to {start:0.###} mm for the next sample…";
        Trace($"Returning stage to {start:0.###} mm");
        try
        {
            await _stage.MoveAbsoluteAsync(start, token).ConfigureAwait(true);
            ProgressMessage = $"Done — {imageCount} images. Stage is back at {_stage.PositionMm:0.###} mm, ready for the next sample.";
            Trace(ProgressMessage);
        }
        catch (OperationCanceledException)
        {
            ProgressMessage = $"Done — {imageCount} images. Return to {start:0.###} mm was cancelled.";
            Trace(ProgressMessage);
        }
        catch (Exception ex)
        {
            BannerMessage = $"The images are ready, but the stage could not return to {start:0.###} mm: {ex.Message}";
            Trace($"Return to start failed: {ex.Message}");
        }
        finally
        {
            IsReturningStage = false;
            RefreshStatus();
        }
    }

    private async Task ShowReviewAsync(SamplingSession session)
    {
        LearnImageSize(session);
        ReviewImages.Clear();
        foreach (var image in session.Images)
        {
            ReviewImages.Add(new ReviewImageItem(image, await ToBitmapAsync(image.PngBytes).ConfigureAwait(true)));
        }

        IsReviewVisible = true;
        if (ReviewImages.Count > 0)
        {
            PreviewImage = ReviewImages[^1].Thumbnail;
            ShowPlaceholderOverlay = false;
        }
    }

    /// <summary>Uses the files a run actually produced to size the disk-space check for the next run.</summary>
    private void LearnImageSize(SamplingSession session)
    {
        var first = session.Images.FirstOrDefault(i => !string.IsNullOrWhiteSpace(i.CziPath));
        if (first?.CziPath is { } czi)
            _zenImageFolder = Path.GetDirectoryName(czi);

        var image = first ?? session.Images.FirstOrDefault();
        if (image is null)
            return;

        long bytes = image.PngBytes?.Length ?? 0;
        foreach (var path in new[] { image.CziPath, image.TiffPath, image.BmpPath })
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                    bytes += new FileInfo(path).Length;
            }
            catch (IOException)
            {
                // Keep the estimate we have.
            }
        }

        if (bytes > 0)
            _bytesPerImage = bytes;
    }

    [RelayCommand]
    private void CancelSampling()
    {
        _runCts?.Cancel();
        _ = _stage.StopAsync();
    }

    [RelayCommand]
    private void DeleteReviewImage(ReviewImageItem? item)
    {
        if (item is null) return;
        item.Model.Keep = false;
        ReviewImages.Remove(item);
    }

    public string BuildDefaultSessionName() =>
        (CurrentSession?.StartedAt ?? DateTimeOffset.Now).ToLocalTime().ToString("yyyy-MM-dd_HH-mm-ss");

    /// <summary>Next folder name after the last one saved (beard_007 → beard_008), or the date and time.</summary>
    public string SuggestFolderName()
    {
        var next = SampleNameSuggester.Next(_uiState.LastFolderName);
        return next.Length > 0 ? next : BuildDefaultSessionName();
    }

    /// <summary>Next image name after the last one saved, or blank (meaning: use the folder name).</summary>
    public string SuggestImageName() => SampleNameSuggester.Next(_uiState.LastImageName);

    /// <summary>Number of images currently kept for saving.</summary>
    public int KeptImageCount => ReviewImages.Count;

    /// <returns>True when the session was saved.</returns>
    public async Task<bool> SaveSessionWithNameAsync(string? customName, string? imageName = null)
    {
        if (CurrentSession is null)
        {
            BannerMessage = "Nothing to save yet.";
            return false;
        }

        foreach (var item in ReviewImages)
            item.Model.Keep = true;

        IsBusy = true;
        try
        {
            var keptIds = ReviewImages.Select(r => r.Model.Id).ToHashSet();
            foreach (var image in CurrentSession.Images)
                image.Keep = keptIds.Contains(image.Id);

            var folder = await _export.SaveSessionAsync(CurrentSession, customName, imageName);
            _sessionSaved = true;
            RememberNames(customName, imageName);
            BannerMessage = $"Saved to: {folder}";
            ProgressMessage = IsReturningStage ? "Session saved. The stage is still returning to the start…" : "Session saved. Ready for the next sample.";
            Trace(BannerMessage);
            return true;
        }
        catch (Exception ex)
        {
            BannerMessage = ex.Message;
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Remembers the names typed (not the automatic date-time name) so the next save can suggest the next ones.</summary>
    private void RememberNames(string? folderName, string? imageName)
    {
        var folder = folderName?.Trim() ?? string.Empty;
        _uiState.LastFolderName = folder == BuildDefaultSessionName() ? string.Empty : folder;
        _uiState.LastImageName = imageName?.Trim() ?? string.Empty;
        _uiState.Save();
    }

    /// <summary>
    /// Throws the current review away. Images that were never saved are deleted from ZEN's image folder too, so
    /// discarded runs do not fill the disk.
    /// </summary>
    public void DiscardSession()
    {
        var removed = 0;
        if (CurrentSession is not null && !_sessionSaved)
            removed = _export.DeleteWorkingFiles(CurrentSession);

        CurrentSession = null;
        _sessionSaved = false;
        ReviewImages.Clear();
        IsReviewVisible = false;
        ProgressMessage = "Session discarded.";
        BannerMessage = string.Empty;
        if (removed > 0)
            Trace($"Session discarded; deleted {removed} unsaved image files.");
    }

    /// <summary>
    /// Connects the stage and the camera once when the app starts (if enabled in Settings), so a session can begin
    /// with Begin Sampling straight away.
    /// </summary>
    public async Task AutoConnectOnceAsync()
    {
        if (_autoConnectDone || !_settings.AutoConnectOnStartup)
            return;
        _autoConnectDone = true;

        if (_stage.IsConnected && _camera.IsConnected)
            return;

        IsBusy = true;
        ProgressMessage = "Connecting the stage and camera…";
        Trace("Auto-connect at startup...");
        var problems = new List<string>();
        try
        {
            if (!_stage.IsConnected)
            {
                try
                {
                    await _stage.ApplyMotionParametersAsync(_settings.VelocityMmPerSec, _settings.AccelerationMmPerSec2).ConfigureAwait(true);
                    if (!await _stage.ConnectAsync().ConfigureAwait(true))
                        problems.Add($"stage: {_stage.Status}");
                }
                catch (Exception ex)
                {
                    problems.Add($"stage: {ex.Message}");
                }

                Trace(_stage.Status);
            }

            if (!_camera.IsConnected)
            {
                try
                {
                    if (!await _camera.ConnectAsync().ConfigureAwait(true))
                        problems.Add($"camera: {_camera.Status}");
                }
                catch (Exception ex)
                {
                    problems.Add($"camera: {ex.Message}");
                }

                Trace(_camera.Status);
            }
        }
        finally
        {
            IsBusy = false;
            RefreshStatus();
        }

        if (problems.Count == 0)
        {
            ProgressMessage = "Stage and camera connected. Ready when you are.";
        }
        else
        {
            ProgressMessage = "Ready when you are.";
            BannerMessage = "Could not connect automatically. " + string.Join(" | ", problems) +
                            " Use the Connect buttons, or turn off auto-connect in Settings → Startup.";
        }
    }

    private void OnFrameReceived(object? sender, CameraFrameEventArgs e)
    {
        bool start;
        lock (_previewGate)
        {
            _pendingFrame = e.Frame;
            start = _previewBusy == 0;
            if (start)
                _previewBusy = 1;
        }

        if (start)
            _ = Task.Run(ConvertLatestFrame);
    }

    /// <summary>
    /// Converts only the newest frame. Frames that arrive during conversion replace the pending
    /// slot and the older one is never expanded to BGRA.
    /// </summary>
    private void ConvertLatestFrame()
    {
        CameraFrame? frame;
        lock (_previewGate)
        {
            frame = _pendingFrame;
            _pendingFrame = null;
        }

        if (frame is null)
        {
            ScheduleNextPreview();
            return;
        }

        MonoFrameEncoder.PreviewBitmap preview;
        try
        {
            preview = MonoFrameEncoder.ToPreviewBgra32(frame);
        }
        catch (Exception ex)
        {
            _dispatcher.TryEnqueue(() => BannerMessage = $"Live frame error: {ex.Message}");
            ScheduleNextPreview();
            return;
        }

        lock (_previewGate)
        {
            if (_pendingFrame is not null)
            {
                ScheduleNextPreview();
                return;
            }
        }

        var queued = _dispatcher.TryEnqueue(() =>
        {
            try
            {
                UpdateLiveBitmap(preview.Bgra, preview.Width, preview.Height);
                ShowPlaceholderOverlay = false;
                IsLive = true;
                CameraStatus = _camera.Status;
                _liveFullscreen?.SetImageSource(PreviewImage);
            }
            catch (Exception ex)
            {
                BannerMessage = $"Live frame error: {ex.Message}";
            }
            finally
            {
                ScheduleNextPreview();
            }
        });

        if (!queued)
            ScheduleNextPreview();
    }

    private void ScheduleNextPreview()
    {
        bool start;
        lock (_previewGate)
        {
            start = _pendingFrame is not null;
            _previewBusy = start ? 1 : 0;
        }

        if (start)
            _ = Task.Run(ConvertLatestFrame);
    }

    private void UpdateLiveBitmap(byte[] bgra, int width, int height)
    {
        if (_liveBitmap is null || _liveBitmap.PixelWidth != width || _liveBitmap.PixelHeight != height)
        {
            _liveBitmap = new WriteableBitmap(width, height);
            PreviewImage = _liveBitmap;
        }

        using (var stream = _liveBitmap.PixelBuffer.AsStream())
        {
            stream.Write(bgra, 0, Math.Min(bgra.Length, (int)stream.Length));
        }

        _liveBitmap.Invalidate();
    }

    private static async Task<BitmapImage> ToBitmapAsync(byte[] pngBytes)
    {
        using var stream = new InMemoryRandomAccessStream();
        await stream.WriteAsync(pngBytes.AsBuffer());
        stream.Seek(0);
        var bitmap = new BitmapImage();
        await bitmap.SetSourceAsync(stream);
        return bitmap;
    }
}

public sealed partial class ReviewImageItem : ObservableObject
{
    public ReviewImageItem(CapturedImage model, BitmapImage thumbnail)
    {
        Model = model;
        Thumbnail = thumbnail;
        Caption = string.IsNullOrEmpty(model.PlaceholderReason)
            ? $"#{model.Index}  @ {model.PositionMm:0.###} mm"
            : $"#{model.Index}  @ {model.PositionMm:0.###} mm — no preview ({model.PlaceholderReason})";
    }

    public CapturedImage Model { get; }
    public BitmapImage Thumbnail { get; }

    [ObservableProperty]
    public partial string Caption { get; set; }
}