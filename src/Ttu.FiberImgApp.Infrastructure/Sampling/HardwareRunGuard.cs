using Ttu.FiberImgApp.Core.Abstractions;

namespace Ttu.FiberImgApp.Infrastructure.Sampling;

/// <summary>
/// Keeps settings changes away from the camera and stage while a sampling run is using them. Settings saved during a
/// run are held and applied as soon as the run (including the return to the start position) finishes, and a run
/// cannot start while saved settings are being applied.
/// </summary>
public sealed class HardwareRunGuard
{
    private readonly IActivityLog _log;
    private readonly object _gate = new();
    private int _activeRuns;
    private bool _applying;
    private Func<Task<string>>? _pending;

    public HardwareRunGuard(IActivityLog log) => _log = log;

    /// <summary>Raised (on a background thread) after settings saved during a run have been applied.</summary>
    public event EventHandler<string>? DeferredSettingsApplied;

    /// <summary>Raised when a run starts or ends (on the thread that started or ended it).</summary>
    public event EventHandler? RunStateChanged;

    public bool IsRunActive
    {
        get { lock (_gate) return _activeRuns > 0; }
    }

    public bool HasPendingSettings
    {
        get { lock (_gate) return _pending is not null; }
    }

    /// <summary>Marks a run as started. Returns null when saved settings are being applied right now.</summary>
    public IDisposable? TryBeginRun()
    {
        lock (_gate)
        {
            if (_applying)
                return null;
            _activeRuns++;
        }

        RunStateChanged?.Invoke(this, EventArgs.Empty);
        return new RunScope(this);
    }

    /// <summary>
    /// Runs <paramref name="apply"/> now, or, during a run, keeps it (replacing any earlier one) until the run ends.
    /// </summary>
    public async Task<(bool Deferred, string Message)> ApplyNowOrAfterRunAsync(Func<Task<string>> apply)
    {
        lock (_gate)
        {
            if (_activeRuns > 0)
            {
                _pending = apply;
                return (true, string.Empty);
            }

            _applying = true;
        }

        try
        {
            return (false, await apply().ConfigureAwait(false));
        }
        finally
        {
            lock (_gate) _applying = false;
        }
    }

    private void EndRun()
    {
        Func<Task<string>>? pending = null;
        lock (_gate)
        {
            _activeRuns = Math.Max(0, _activeRuns - 1);
            if (_activeRuns == 0 && _pending is not null)
            {
                pending = _pending;
                _pending = null;
                _applying = true;
            }
        }

        RunStateChanged?.Invoke(this, EventArgs.Empty);
        if (pending is not null)
            _ = ApplyPendingAsync(pending);
    }

    private async Task ApplyPendingAsync(Func<Task<string>> apply)
    {
        try
        {
            var message = await apply().ConfigureAwait(false);
            var text = string.IsNullOrWhiteSpace(message)
                ? "Settings saved during the run have been applied."
                : $"Settings saved during the run have been applied. {message}";
            _log.Write("settings", text);
            DeferredSettingsApplied?.Invoke(this, text);
        }
        catch (Exception ex)
        {
            var text = $"Settings saved during the run could not be applied: {ex.Message}";
            _log.Write("settings", text);
            DeferredSettingsApplied?.Invoke(this, text);
        }
        finally
        {
            lock (_gate) _applying = false;
        }
    }

    private sealed class RunScope(HardwareRunGuard owner) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
                owner.EndRun();
        }
    }
}
