using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Ttu.FiberImgApp.Core.Abstractions;
using Ttu.FiberImgApp.Core.Configuration;
using Ttu.FiberImgApp.Core.Models;
using Ttu.FiberImgApp.Core.Sampling;
using Ttu.FiberImgApp.Infrastructure.Sampling;

namespace Ttu.FiberImgApp.Infrastructure.Tests;

/// <summary>Run guard, name suggestions, remembered values, disk-space check and working-file cleanup.</summary>
public sealed class WorkflowConvenienceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "fiberimg-workflow-tests", Guid.NewGuid().ToString("N"));

    public WorkflowConvenienceTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); }
        catch (IOException) { }
    }

    // ---------------------------------------------------------------- settings during a run

    [Fact]
    public async Task Settings_saved_while_idle_are_applied_immediately()
    {
        var guard = new HardwareRunGuard(new SilentLog());
        var applied = 0;

        var result = await guard.ApplyNowOrAfterRunAsync(() => { applied++; return Task.FromResult("done"); });

        Assert.False(result.Deferred);
        Assert.Equal("done", result.Message);
        Assert.Equal(1, applied);
    }

    [Fact]
    public async Task Settings_saved_during_a_run_wait_until_it_ends_and_only_the_latest_save_is_applied()
    {
        var guard = new HardwareRunGuard(new SilentLog());
        var applied = new List<string>();
        var done = new TaskCompletionSource<string>();
        guard.DeferredSettingsApplied += (_, message) => done.TrySetResult(message);

        var run = guard.TryBeginRun()!;
        var first = await guard.ApplyNowOrAfterRunAsync(() => { applied.Add("first"); return Task.FromResult(""); });
        var second = await guard.ApplyNowOrAfterRunAsync(() => { applied.Add("second"); return Task.FromResult("switched"); });

        Assert.True(first.Deferred);
        Assert.True(second.Deferred);
        Assert.Empty(applied); // nothing touches the hardware mid-run

        run.Dispose();
        var message = await done.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(["second"], applied);
        Assert.Contains("switched", message);
        Assert.False(guard.IsRunActive);
    }

    [Fact]
    public async Task A_run_cannot_start_while_saved_settings_are_being_applied()
    {
        var guard = new HardwareRunGuard(new SilentLog());
        var release = new TaskCompletionSource();
        var applying = guard.ApplyNowOrAfterRunAsync(async () => { await release.Task; return ""; });

        Assert.Null(guard.TryBeginRun());

        release.SetResult();
        await applying;
        using var run = guard.TryBeginRun();
        Assert.NotNull(run);
    }

    [Fact]
    public void Run_state_changes_are_announced_and_ending_twice_is_harmless()
    {
        var guard = new HardwareRunGuard(new SilentLog());
        var changes = 0;
        guard.RunStateChanged += (_, _) => changes++;

        var run = guard.TryBeginRun()!;
        Assert.True(guard.IsRunActive);
        run.Dispose();
        run.Dispose();

        Assert.False(guard.IsRunActive);
        Assert.Equal(2, changes);
    }

    // ---------------------------------------------------------------- name suggestions

    [Theory]
    [InlineData("beard_007", "beard_008")]
    [InlineData("beard_009", "beard_010")]
    [InlineData("S9", "S10")]
    [InlineData("Bale12-3", "Bale12-4")]
    [InlineData("beardA", "beardA")]
    [InlineData("  sample_1  ", "sample_2")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void The_next_name_increments_a_trailing_number_and_keeps_its_padding(string? last, string expected)
    {
        Assert.Equal(expected, SampleNameSuggester.Next(last));
    }

    // ---------------------------------------------------------------- remembered values

    [Fact]
    public void Names_and_image_count_are_remembered_between_launches()
    {
        var path = Path.Combine(_root, "ui-state.json");
        var store = new UiStateStore(path) { LastFolderName = "Bale12", LastImageName = "beard_004", ImageCount = 25 };
        store.Save();

        var reloaded = new UiStateStore(path);

        Assert.Equal("Bale12", reloaded.LastFolderName);
        Assert.Equal("beard_004", reloaded.LastImageName);
        Assert.Equal(25, reloaded.ImageCount);
    }

    [Fact]
    public void A_damaged_or_missing_state_file_falls_back_to_the_defaults()
    {
        var path = Path.Combine(_root, "ui-state.json");
        File.WriteAllText(path, "{ not json");

        var store = new UiStateStore(path);
        var missing = new UiStateStore(Path.Combine(_root, "nope", "ui-state.json"));

        Assert.Equal(10, store.ImageCount);
        Assert.Equal(string.Empty, store.LastImageName);
        Assert.Equal(10, missing.ImageCount);
    }

    // ---------------------------------------------------------------- disk space

    [Fact]
    public void A_run_needs_room_twice_when_ZEN_and_the_sessions_folder_share_a_drive()
    {
        var needs = DiskSpace.Requirements(10, 100, @"C:\Sessions", @"C:\ZenImages");

        Assert.Equal(2000, needs[@"C:\"]);
    }

    [Fact]
    public void Separate_drives_each_need_room_for_one_copy()
    {
        var needs = DiskSpace.Requirements(10, 100, @"D:\Sessions", @"C:\ZenImages");

        Assert.Equal(1000, needs[@"C:\"]);
        Assert.Equal(1000, needs[@"D:\"]);
    }

    // ---------------------------------------------------------------- cleaning up ZEN's image folder

    [Fact]
    public async Task Saving_moves_the_working_files_out_of_ZENs_folder_into_the_session()
    {
        var zen = Directory.CreateDirectory(Path.Combine(_root, "zen")).FullName;
        var czi = Write(zen, "Capture_20261202_100000_000.czi", "czi-bytes");
        var tif = Write(zen, "Capture_20261202_100000_000.tif", "tif-bytes");
        var sut = Export();
        var session = Session(1);
        session.Images[0].CziPath = czi;
        session.Images[0].TiffPath = tif;

        var folder = await sut.SaveSessionAsync(session, "Bale12", "beard");

        Assert.False(File.Exists(czi));
        Assert.False(File.Exists(tif));
        Assert.Equal("czi-bytes", File.ReadAllText(Path.Combine(folder, "beard_1.czi")));
        Assert.Equal(Path.Combine(folder, "beard_1.czi"), session.Images[0].CziPath); // a second save still finds it
    }

    [Fact]
    public async Task Images_deleted_in_review_have_their_working_files_removed_when_the_rest_are_saved()
    {
        var zen = Directory.CreateDirectory(Path.Combine(_root, "zen")).FullName;
        var keptCzi = Write(zen, "Capture_1.czi", "a");
        var droppedCzi = Write(zen, "Capture_2.czi", "b");
        var session = Session(2);
        session.Images[0].CziPath = keptCzi;
        session.Images[1].CziPath = droppedCzi;
        session.Images[1].Keep = false;

        await Export().SaveSessionAsync(session, "S", "s");

        Assert.False(File.Exists(droppedCzi));
    }

    [Fact]
    public void Discarding_deletes_only_the_files_this_app_created()
    {
        var zen = Directory.CreateDirectory(Path.Combine(_root, "zen")).FullName;
        var working = Write(zen, "Capture_1.czi", "a");
        var simulator = Write(zen, "sim_1.bmp", "b");
        var someoneElses = Write(zen, "MyExperiment.czi", "c");
        var session = Session(3);
        session.Images[0].CziPath = working;
        session.Images[1].BmpPath = simulator;
        session.Images[2].CziPath = someoneElses;

        var deleted = Export().DeleteWorkingFiles(session);

        Assert.Equal(2, deleted);
        Assert.False(File.Exists(working));
        Assert.False(File.Exists(simulator));
        Assert.True(File.Exists(someoneElses));
    }

    [Fact]
    public void Saved_session_files_are_never_treated_as_working_files()
    {
        var sessions = Path.Combine(_root, "sessions", "Bale12");
        Directory.CreateDirectory(sessions);
        var saved = Write(sessions, "Capture_1.czi", "kept");
        var session = Session(1);
        session.Images[0].CziPath = saved;

        Assert.Equal(0, Export().DeleteWorkingFiles(session));
        Assert.True(File.Exists(saved));
    }

    // ---------------------------------------------------------------- helpers

    private SessionExportService Export() => new(
        Options.Create(new CaptureOptions()),
        new AppSettingsState { SessionsRootPath = Path.Combine(_root, "sessions") },
        NullLogger<SessionExportService>.Instance);

    private static string Write(string folder, string name, string content)
    {
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, content);
        return path;
    }

    private static SamplingSession Session(int imageCount)
    {
        var session = new SamplingSession { MinMm = 0, MaxMm = 10, RequestedCount = imageCount };
        for (var i = 1; i <= imageCount; i++)
        {
            session.Images.Add(new CapturedImage
            {
                Index = i,
                PositionMm = i,
                CapturedAt = DateTimeOffset.Now,
                PngBytes = [0x89, 0x50, 0x4E, 0x47],
                Keep = true,
            });
        }

        return session;
    }

    private sealed class SilentLog : IActivityLog
    {
        public event EventHandler? Changed { add { } remove { } }
        public IReadOnlyList<string> Lines => [];
        public string Text => string.Empty;
        public void Write(string message) { }
        public void Write(string category, string message) { }
        public void Clear() { }
    }
}
