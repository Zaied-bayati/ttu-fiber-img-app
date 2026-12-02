using Microsoft.Extensions.Options;
using Ttu.FiberImgApp.Core.Abstractions;
using Ttu.FiberImgApp.Core.Configuration;
using Ttu.FiberImgApp.Core.Models;
using Ttu.FiberImgApp.Integrations.Thorlabs;
using Ttu.FiberImgApp.Integrations.Zen;

namespace Ttu.FiberImgApp.Infrastructure.Tests;

/// <summary>Settings → Save must take effect without restarting the app.</summary>
public class LiveSettingsTests
{
    // ---------------------------------------------------------------- camera

    [Fact]
    public async Task Turning_the_camera_simulator_off_switches_to_ZEN_and_reconnects_if_it_was_connected()
    {
        var options = new ZenOptions { UseSimulator = true };
        var sim = new FakeCamera();
        var zen = new FakeCamera();
        var camera = new SwitchableCameraService(() => sim, () => zen, Options.Create(options));
        await camera.ConnectAsync();

        options.UseSimulator = false;
        var change = await camera.ApplySettingsAsync();

        Assert.False(camera.UsesSimulator);
        Assert.Equal(1, sim.Disconnects);
        Assert.Equal(1, zen.Connects);
        Assert.Contains("ZEN", change);
    }

    [Fact]
    public async Task Switching_while_live_stops_the_old_live_view_first()
    {
        var options = new ZenOptions { UseSimulator = true };
        var sim = new FakeCamera();
        var camera = new SwitchableCameraService(() => sim, () => new FakeCamera(), Options.Create(options));
        await camera.ConnectAsync();
        await camera.StartLiveAsync();

        options.UseSimulator = false;
        var change = await camera.ApplySettingsAsync();

        Assert.Equal(1, sim.LiveStops);
        Assert.Contains("Start live", change);
    }

    [Fact]
    public async Task Changing_the_ZEN_host_reconnects_a_connected_camera()
    {
        var options = new ZenOptions { UseSimulator = false, Host = "localhost" };
        var zen = new FakeCamera();
        var camera = new SwitchableCameraService(() => new FakeCamera(), () => zen, Options.Create(options));
        await camera.ConnectAsync();

        options.Host = "lab-pc";
        var change = await camera.ApplySettingsAsync();

        Assert.Equal(2, zen.Connects);
        Assert.Contains("reconnected", change);
    }

    [Fact]
    public async Task Saving_unchanged_settings_does_nothing()
    {
        var options = new ZenOptions { UseSimulator = false };
        var zen = new FakeCamera();
        var camera = new SwitchableCameraService(() => new FakeCamera(), () => zen, Options.Create(options));
        await camera.ConnectAsync();

        Assert.Null(await camera.ApplySettingsAsync());
        Assert.Equal(1, zen.Connects);
    }

    [Fact]
    public async Task A_disconnected_camera_is_not_connected_by_saving()
    {
        var options = new ZenOptions { UseSimulator = true };
        var zen = new FakeCamera();
        var camera = new SwitchableCameraService(() => new FakeCamera(), () => zen, Options.Create(options));

        options.UseSimulator = false;
        await camera.ApplySettingsAsync();

        Assert.False(camera.UsesSimulator);
        Assert.Equal(0, zen.Connects);
    }

    [Fact]
    public async Task Live_frames_are_forwarded_only_from_the_camera_in_use()
    {
        var options = new ZenOptions { UseSimulator = true };
        var sim = new FakeCamera();
        var zen = new FakeCamera();
        var camera = new SwitchableCameraService(() => sim, () => zen, Options.Create(options));
        var received = 0;
        camera.FrameReceived += (_, _) => received++;

        sim.RaiseFrame();
        options.UseSimulator = false;
        await camera.ApplySettingsAsync();
        sim.RaiseFrame(); // the old camera no longer reaches the app
        zen.RaiseFrame();

        Assert.Equal(2, received);
    }

    [Fact]
    public async Task Begin_Sampling_captures_go_to_the_active_cameras_full_capture_not_the_preview_only_default()
    {
        var zen = new FakeCamera();
        var camera = new SwitchableCameraService(() => new FakeCamera(), () => zen, Options.Create(new ZenOptions { UseSimulator = false }));

        var capture = await ((ICameraService)camera).CaptureAcquisitionAsync();

        Assert.Equal("full.czi", capture.CziPath);
    }

    [Fact]
    public async Task The_simulator_camera_is_not_created_when_ZEN_is_in_use()
    {
        var created = false;
        var camera = new SwitchableCameraService(
            () => { created = true; return new FakeCamera(); },
            () => new FakeCamera(),
            Options.Create(new ZenOptions { UseSimulator = false }));

        await camera.ConnectAsync();

        Assert.False(created);
    }

    // ---------------------------------------------------------------- stage

    [Fact]
    public async Task Turning_the_stage_simulator_off_switches_to_the_real_stage_and_reconnects()
    {
        var options = new ThorlabsOptions { UseSimulator = true };
        var sim = new FakeStage();
        var real = new FakeStage();
        var stage = new SwitchableThorlabsClient(() => sim, () => real, Options.Create(options));
        await stage.ConnectAsync();

        options.UseSimulator = false;
        var change = await stage.ApplySettingsAsync();

        Assert.False(stage.UsesSimulator);
        Assert.Equal(1, sim.Disconnects);
        Assert.Equal(1, real.Connects);
        Assert.Contains("real Thorlabs stage", change);
    }

    [Fact]
    public async Task Changing_the_stage_channel_reconnects_a_connected_stage()
    {
        var options = new ThorlabsOptions { UseSimulator = false, Channel = 1 };
        var real = new FakeStage();
        var stage = new SwitchableThorlabsClient(() => new FakeStage(), () => real, Options.Create(options));
        await stage.ConnectAsync();

        options.Channel = 2;
        await stage.ApplySettingsAsync();

        Assert.Equal(1, real.Disconnects);
        Assert.Equal(2, real.Connects);
    }

    [Fact]
    public async Task Changing_only_speed_or_travel_limits_does_not_reconnect_the_stage()
    {
        var options = new ThorlabsOptions { UseSimulator = false };
        var real = new FakeStage();
        var stage = new SwitchableThorlabsClient(() => new FakeStage(), () => real, Options.Create(options));
        await stage.ConnectAsync();

        options.MaxMm = 50;
        options.VelocityMmPerSec = 2;

        Assert.Null(await stage.ApplySettingsAsync());
        Assert.Equal(1, real.Connects);
    }

    [Fact]
    public async Task Connect_from_Settings_switches_without_connecting_twice()
    {
        var options = new ThorlabsOptions { UseSimulator = true };
        var real = new FakeStage();
        var stage = new SwitchableThorlabsClient(() => new FakeStage(), () => real, Options.Create(options));

        options.UseSimulator = false;
        await stage.ApplySettingsAsync(reconnect: false);
        await stage.ConnectAsync();

        Assert.Equal(1, real.Connects);
    }

    // ---------------------------------------------------------------- fakes

    private sealed class FakeCamera : ICameraService
    {
        public int Connects;
        public int Disconnects;
        public int LiveStops;

        public string Status => IsConnected ? "connected" : "disconnected";
        public bool IsConnected { get; private set; }
        public bool IsLive { get; private set; }

        public event EventHandler<CameraFrameEventArgs>? FrameReceived;

        public void RaiseFrame() => FrameReceived?.Invoke(this, new CameraFrameEventArgs(new CameraFrame
        {
            RawPixels = [0],
            Width = 1,
            Height = 1,
            PixelFormat = CameraPixelFormat.Gray8,
        }));

        public Task<bool> ConnectAsync(CancellationToken cancellationToken = default)
        {
            Connects++;
            IsConnected = true;
            return Task.FromResult(true);
        }

        public Task DisconnectAsync(CancellationToken cancellationToken = default)
        {
            Disconnects++;
            IsConnected = false;
            IsLive = false;
            return Task.CompletedTask;
        }

        public Task StartLiveAsync(CancellationToken cancellationToken = default)
        {
            IsLive = true;
            return Task.CompletedTask;
        }

        public Task StopLiveAsync(CancellationToken cancellationToken = default)
        {
            LiveStops++;
            IsLive = false;
            return Task.CompletedTask;
        }

        public Task<byte[]> CaptureStillAsync(CancellationToken cancellationToken = default) => Task.FromResult(new byte[] { 1 });

        public Task<CameraCapture> CaptureAcquisitionAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new CameraCapture { PreviewPng = [1], CziPath = "full.czi" });

        public Task<byte[]> GetPreviewFrameAsync(CancellationToken cancellationToken = default) => Task.FromResult(new byte[] { 1 });
    }

    private sealed class FakeStage : IThorlabsClient
    {
        public int Connects;
        public int Disconnects;

        public string Status => IsConnected ? "connected" : "disconnected";
        public bool IsConnected { get; private set; }
        public bool IsMoving => false;
        public double PositionMm { get; private set; }

        public Task<bool> ConnectAsync(CancellationToken cancellationToken = default)
        {
            Connects++;
            IsConnected = true;
            return Task.FromResult(true);
        }

        public Task DisconnectAsync(CancellationToken cancellationToken = default)
        {
            Disconnects++;
            IsConnected = false;
            return Task.CompletedTask;
        }

        public Task HomeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task MoveAbsoluteAsync(double positionMm, CancellationToken cancellationToken = default)
        {
            PositionMm = positionMm;
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task ApplyMotionParametersAsync(double velocityMmPerSec, double accelerationMmPerSec2, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RefreshPositionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public IReadOnlyList<string> ListDevices() => [];
    }
}
