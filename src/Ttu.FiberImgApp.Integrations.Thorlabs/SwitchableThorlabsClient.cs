using Microsoft.Extensions.Options;
using Ttu.FiberImgApp.Core.Abstractions;
using Ttu.FiberImgApp.Core.Configuration;

namespace Ttu.FiberImgApp.Integrations.Thorlabs;

/// <summary>
/// The stage the rest of the app talks to. It forwards to either the simulator or the real XA stage, chosen from
/// the current settings, and can switch between them (or reconnect with a new serial number / channel) while the
/// app runs. Each implementation is only created the first time it is needed.
/// </summary>
public sealed class SwitchableThorlabsClient : IThorlabsClient, ILiveReconfigurable
{
    private readonly Lazy<IThorlabsClient> _simulator;
    private readonly Lazy<IThorlabsClient> _hardware;
    private readonly ThorlabsOptions _options;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile IThorlabsClient _active;
    private ConnectionSettings? _connectedWith;

    public SwitchableThorlabsClient(
        Func<IThorlabsClient> simulator,
        Func<IThorlabsClient> hardware,
        IOptions<ThorlabsOptions> options)
    {
        _simulator = new Lazy<IThorlabsClient>(simulator);
        _hardware = new Lazy<IThorlabsClient>(hardware);
        _options = options.Value;
        _active = _options.UseSimulator ? _simulator.Value : _hardware.Value;
    }

    /// <summary>True while the simulator (not the real stage) is in use.</summary>
    public bool UsesSimulator => _simulator.IsValueCreated && ReferenceEquals(_active, _simulator.Value);

    public string Status => _active.Status;
    public bool IsConnected => _active.IsConnected;
    public bool IsMoving => _active.IsMoving;
    public double PositionMm => _active.PositionMm;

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

    public Task HomeAsync(CancellationToken cancellationToken = default) => _active.HomeAsync(cancellationToken);

    public Task MoveAbsoluteAsync(double positionMm, CancellationToken cancellationToken = default) =>
        _active.MoveAbsoluteAsync(positionMm, cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken = default) => _active.StopAsync(cancellationToken);

    public Task ApplyMotionParametersAsync(double velocityMmPerSec, double accelerationMmPerSec2, CancellationToken cancellationToken = default) =>
        _active.ApplyMotionParametersAsync(velocityMmPerSec, accelerationMmPerSec2, cancellationToken);

    public Task RefreshPositionAsync(CancellationToken cancellationToken = default) => _active.RefreshPositionAsync(cancellationToken);

    public IReadOnlyList<string> ListDevices() => _active.ListDevices();

    public async Task<string?> ApplySettingsAsync(bool reconnect = true, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var wanted = _options.UseSimulator ? _simulator.Value : _hardware.Value;
            var wasConnected = _active.IsConnected;

            if (!ReferenceEquals(wanted, _active))
            {
                var old = _active;
                if (wasConnected)
                {
                    try { await old.DisconnectAsync(cancellationToken).ConfigureAwait(false); }
                    catch (Exception) when (!cancellationToken.IsCancellationRequested) { /* switching away anyway */ }
                }

                _active = wanted;
                _connectedWith = null;
                var name = _options.UseSimulator ? "the stage simulator" : "the real Thorlabs stage";
                if (!wasConnected || !reconnect)
                    return $"Stage now uses {name}.";

                await _active.ApplyMotionParametersAsync(_options.VelocityMmPerSec, _options.AccelerationMmPerSec2, cancellationToken).ConfigureAwait(false);
                var ok = await ConnectAsync(cancellationToken).ConfigureAwait(false);
                return ok ? $"Stage switched to {name} and connected." : $"Stage switched to {name}, but it did not connect: {_active.Status}";
            }

            if (reconnect && wasConnected && _connectedWith is { } used && used != ConnectionSettings.From(_options))
            {
                await DisconnectAsync(cancellationToken).ConfigureAwait(false);
                var ok = await ConnectAsync(cancellationToken).ConfigureAwait(false);
                return ok ? "Stage reconnected with the new serial number / channel." : $"Stage did not reconnect: {_active.Status}";
            }

            return null;
        }
        finally
        {
            _gate.Release();
        }
    }

    private readonly record struct ConnectionSettings(string SerialNumber, int Channel)
    {
        public static ConnectionSettings From(ThorlabsOptions o) => new(o.SerialNumber?.Trim() ?? string.Empty, o.Channel);
    }
}
