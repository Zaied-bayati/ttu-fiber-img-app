using Microsoft.Extensions.Options;
using Ttu.FiberImgApp.Core.Abstractions;
using Ttu.FiberImgApp.Core.Configuration;
using Ttu.FiberImgApp.Core.Models;

namespace Ttu.FiberImgApp.Integrations.Zen;

/// <summary>
/// The camera the rest of the app talks to. It forwards to either the simulator camera or ZEN, chosen from the
/// current settings, and can switch between them, or reconnect to ZEN with a new host / port / experiment / token,
/// while the app runs. Live frames are forwarded only from the camera in use. Each camera is created the first time
/// it is needed.
/// </summary>
public sealed class SwitchableCameraService : ICameraService, IZenClient, ILiveReconfigurable
{
    private readonly Lazy<ICameraService> _simulator;
    private readonly Lazy<ICameraService> _zen;
    private readonly ZenOptions _options;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile ICameraService _active;
    private ConnectionSettings? _connectedWith;

    public SwitchableCameraService(
        Func<ICameraService> simulator,
        Func<ICameraService> zen,
        IOptions<ZenOptions> options)
    {
        _simulator = new Lazy<ICameraService>(simulator);
        _zen = new Lazy<ICameraService>(zen);
        _options = options.Value;
        _active = _options.UseSimulator ? _simulator.Value : _zen.Value;
        _active.FrameReceived += OnInnerFrame;
    }

    public event EventHandler<CameraFrameEventArgs>? FrameReceived;

    /// <summary>True while the simulator camera (not ZEN) is in use.</summary>
    public bool UsesSimulator => _simulator.IsValueCreated && ReferenceEquals(_active, _simulator.Value);

    public string Status => _active.Status;
    public bool IsConnected => _active.IsConnected;
    public bool IsLive => _active.IsLive;

    public async Task<bool> ConnectAsync(CancellationToken cancellationToken = default)
    {
        var ok = await _active.ConnectAsync(cancellationToken).ConfigureAwait(false);
        if (ok)
            _connectedWith = ConnectionSettings.From(_options);
        return ok;
    }

    public async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        await _active.DisconnectAsync(cancellationToken).ConfigureAwait(false);
        _connectedWith = null;
    }

    public Task StartLiveAsync(CancellationToken cancellationToken = default) => _active.StartLiveAsync(cancellationToken);
    public Task StopLiveAsync(CancellationToken cancellationToken = default) => _active.StopLiveAsync(cancellationToken);
    public Task<byte[]> CaptureStillAsync(CancellationToken cancellationToken = default) => _active.CaptureStillAsync(cancellationToken);

    // Must be forwarded explicitly: the interface's default would only wrap CaptureStillAsync and lose the CZI/TIFF/BMP.
    public Task<CameraCapture> CaptureAcquisitionAsync(CancellationToken cancellationToken = default) =>
        _active.CaptureAcquisitionAsync(cancellationToken);

    public Task<byte[]> GetPreviewFrameAsync(CancellationToken cancellationToken = default) => _active.GetPreviewFrameAsync(cancellationToken);

    public Task<ZenStreamProbeResult> ProbeStreamAsync(TimeSpan listenFor, CancellationToken cancellationToken = default)
    {
        if (_active is IZenClient zen)
            return zen.ProbeStreamAsync(listenFor, cancellationToken);

        return Task.FromResult(new ZenStreamProbeResult
        {
            Summary = "ZEN simulator mode: there is no Gateway to listen to. Turn off \"Use ZEN simulator\", " +
                      "click Save settings, then run Detect stream channel again.",
        });
    }

    public async Task<string?> ApplySettingsAsync(bool reconnect = true, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var wanted = _options.UseSimulator ? _simulator.Value : _zen.Value;
            var wasConnected = _active.IsConnected;
            var wasLive = _active.IsLive;

            if (!ReferenceEquals(wanted, _active))
            {
                var old = _active;
                try
                {
                    if (wasLive)
                        await old.StopLiveAsync(cancellationToken).ConfigureAwait(false);
                    if (wasConnected)
                        await old.DisconnectAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (Exception) when (!cancellationToken.IsCancellationRequested)
                {
                    // Switching away anyway.
                }

                old.FrameReceived -= OnInnerFrame;
                _active = wanted;
                _active.FrameReceived += OnInnerFrame;
                _connectedWith = null;

                var name = _options.UseSimulator ? "the camera simulator" : "ZEN";
                var liveNote = wasLive ? " Live view was stopped; press Start live to resume." : string.Empty;
                if (!wasConnected || !reconnect)
                    return $"Camera now uses {name}.{liveNote}";

                var ok = await ConnectAsync(cancellationToken).ConfigureAwait(false);
                return ok
                    ? $"Camera switched to {name} and connected.{liveNote}"
                    : $"Camera switched to {name}, but it did not connect: {_active.Status}{liveNote}";
            }

            if (reconnect && wasConnected && !UsesSimulator && _connectedWith is { } used && used != ConnectionSettings.From(_options))
            {
                if (wasLive)
                    await _active.StopLiveAsync(cancellationToken).ConfigureAwait(false);
                var ok = await ConnectAsync(cancellationToken).ConfigureAwait(false);
                var liveNote = wasLive ? " Live view was stopped; press Start live to resume." : string.Empty;
                return ok
                    ? $"Camera reconnected to ZEN with the new settings.{liveNote}"
                    : $"Camera did not reconnect to ZEN: {_active.Status}{liveNote}";
            }

            return null;
        }
        finally
        {
            _gate.Release();
        }
    }

    private void OnInnerFrame(object? sender, CameraFrameEventArgs e)
    {
        if (ReferenceEquals(sender, _active))
            FrameReceived?.Invoke(this, e);
    }

    private readonly record struct ConnectionSettings(
        string Host,
        int Port,
        string ExperimentName,
        string ApiToken,
        string? ApiTokenFilePath,
        string CertificatePath,
        bool AllowUntrustedCertificate)
    {
        public static ConnectionSettings From(ZenOptions o) => new(
            o.Host ?? string.Empty,
            o.Port,
            o.ExperimentName ?? string.Empty,
            o.ApiToken ?? string.Empty,
            o.ApiTokenFilePath,
            o.CertificatePath ?? string.Empty,
            o.AllowUntrustedCertificate);
    }
}
