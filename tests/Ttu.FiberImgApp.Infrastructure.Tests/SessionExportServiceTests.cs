using System.Buffers.Binary;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Ttu.FiberImgApp.Core.Configuration;
using Ttu.FiberImgApp.Core.Imaging;
using Ttu.FiberImgApp.Core.Models;
using Ttu.FiberImgApp.Infrastructure.Sampling;

namespace Ttu.FiberImgApp.Infrastructure.Tests;

public sealed class SessionExportServiceTests
{
    [Fact]
    public async Task SaveSessionAsync_AppendsNumericSuffixOnCollision()
    {
        var root = Path.Combine(Path.GetTempPath(), "fiberimg-export-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            var settings = new AppSettingsState { SessionsRootPath = root };
            var options = Options.Create(new CaptureOptions());
            var sut = new SessionExportService(options, settings, NullLogger<SessionExportService>.Instance);

            var started = DateTimeOffset.Parse("2026-09-15T14:30:00-05:00");
            var sessionA = MakeSession(started, Guid.NewGuid());
            var sessionB = MakeSession(started, Guid.NewGuid());

            var pathA = await sut.SaveSessionAsync(sessionA);
            var pathB = await sut.SaveSessionAsync(sessionB);

            Assert.NotEqual(pathA, pathB);
            Assert.True(Directory.Exists(pathA));
            Assert.True(Directory.Exists(pathB));
            Assert.True(File.Exists(Path.Combine(pathA, "session.json")));
            Assert.True(File.Exists(Path.Combine(pathB, "session.json")));
            Assert.Equal(Path.GetFileName(pathA) + "_2", Path.GetFileName(pathB));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task SaveSessionAsync_SanitizesInvalidCharactersInCustomName()
    {
        var root = Path.Combine(Path.GetTempPath(), "fiberimg-export-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            var settings = new AppSettingsState { SessionsRootPath = root };
            var sut = new SessionExportService(Options.Create(new CaptureOptions()), settings, NullLogger<SessionExportService>.Instance);
            var session = MakeSession(DateTimeOffset.Parse("2026-09-15T14:30:00-05:00"), Guid.NewGuid());

            var folder = await sut.SaveSessionAsync(session, customName: "Bad:Name?");
            var folderName = Path.GetFileName(folder);

            Assert.All(Path.GetInvalidFileNameChars(), ch => Assert.DoesNotContain(ch, folderName));
            Assert.Equal("Bad_Name", folderName);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task SaveSessionAsync_BlankCustomName_FallsBackToDefault()
    {
        var root = Path.Combine(Path.GetTempPath(), "fiberimg-export-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            var settings = new AppSettingsState { SessionsRootPath = root };
            var sut = new SessionExportService(Options.Create(new CaptureOptions()), settings, NullLogger<SessionExportService>.Instance);
            var started = DateTimeOffset.Parse("2026-09-15T14:30:00-05:00");
            var session = MakeSession(started, Guid.NewGuid());

            var folder = await sut.SaveSessionAsync(session, customName: "   ");

            Assert.Equal("2026-09-15_14-30-00", Path.GetFileName(folder));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task SaveSessionAsync_CustomName_CollisionGetsNumericSuffix()
    {
        var root = Path.Combine(Path.GetTempPath(), "fiberimg-export-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            var settings = new AppSettingsState { SessionsRootPath = root };
            var sut = new SessionExportService(Options.Create(new CaptureOptions()), settings, NullLogger<SessionExportService>.Instance);
            var sessionA = MakeSession(DateTimeOffset.Parse("2026-09-15T14:30:00-05:00"), Guid.NewGuid());
            var sessionB = MakeSession(DateTimeOffset.Parse("2026-09-15T15:00:00-05:00"), Guid.NewGuid());

            var pathA = await sut.SaveSessionAsync(sessionA, customName: "Fiber Batch 1");
            var pathB = await sut.SaveSessionAsync(sessionB, customName: "Fiber Batch 1");

            Assert.Equal("Fiber Batch 1", Path.GetFileName(pathA));
            Assert.Equal("Fiber Batch 1_2", Path.GetFileName(pathB));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task SaveSessionAsync_CopiesCziWithoutOverwriting()
    {
        var root = Path.Combine(Path.GetTempPath(), "fiberimg-export-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var czi = Path.Combine(root, "source.czi");
        await File.WriteAllTextAsync(czi, "czi-master");

        try
        {
            var settings = new AppSettingsState { SessionsRootPath = root };
            var sut = new SessionExportService(Options.Create(new CaptureOptions()), settings, NullLogger<SessionExportService>.Instance);
            var session = MakeSession(DateTimeOffset.Parse("2026-09-28T14:08:12-05:00"), Guid.NewGuid());
            session.Images[0].CziPath = czi;

            var folder = await sut.SaveSessionAsync(session);
            var copied = Directory.GetFiles(folder, "*.czi");
            Assert.Single(copied);
            Assert.Equal("czi-master", await File.ReadAllTextAsync(copied[0]));
            Assert.True(File.Exists(czi));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task SaveSessionAsync_CopiesBmpAlongsidePng()
    {
        var root = Path.Combine(Path.GetTempPath(), "fiberimg-export-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var bmp = Path.Combine(root, "source.bmp");
        await File.WriteAllBytesAsync(bmp, new byte[] { (byte)'B', (byte)'M', 0, 0 });

        try
        {
            var settings = new AppSettingsState { SessionsRootPath = root };
            var sut = new SessionExportService(Options.Create(new CaptureOptions()), settings, NullLogger<SessionExportService>.Instance);
            var session = MakeSession(DateTimeOffset.Parse("2026-09-28T14:08:12-05:00"), Guid.NewGuid());
            session.Images[0].BmpPath = bmp;

            var folder = await sut.SaveSessionAsync(session);
            var copied = Directory.GetFiles(folder, "*.bmp");
            Assert.Single(copied);
            Assert.True(File.Exists(Directory.GetFiles(folder, "*.png").Single()));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Images_are_named_after_the_chosen_image_name_and_numbered_in_order()
    {
        var root = Path.Combine(Path.GetTempPath(), "fiberimg-export-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var czi = Path.Combine(root, "source.czi");
        await File.WriteAllTextAsync(czi, "czi");

        try
        {
            var settings = new AppSettingsState { SessionsRootPath = root };
            var sut = new SessionExportService(Options.Create(new CaptureOptions()), settings, NullLogger<SessionExportService>.Instance);
            var session = MakeSession(DateTimeOffset.Parse("2026-12-02T10:00:00-06:00"), Guid.NewGuid(), imageCount: 3);
            session.Images[0].CziPath = czi;

            var folder = await sut.SaveSessionAsync(session, customName: "Bale 12", imageName: "beardA");

            Assert.Equal("Bale 12", Path.GetFileName(folder));
            Assert.Equal(
                ["beardA_1.png", "beardA_2.png", "beardA_3.png"],
                Directory.GetFiles(folder, "*.png").Select(f => Path.GetFileName(f)).Order().ToArray());
            Assert.True(File.Exists(Path.Combine(folder, "beardA_1.czi")));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Numbering_has_no_gaps_when_images_were_deleted_in_review()
    {
        var root = Path.Combine(Path.GetTempPath(), "fiberimg-export-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            var settings = new AppSettingsState { SessionsRootPath = root };
            var sut = new SessionExportService(Options.Create(new CaptureOptions()), settings, NullLogger<SessionExportService>.Instance);
            var session = MakeSession(DateTimeOffset.Parse("2026-12-02T10:00:00-06:00"), Guid.NewGuid(), imageCount: 3);
            session.Images[1].Keep = false; // deleted in review

            var folder = await sut.SaveSessionAsync(session, imageName: "s");

            Assert.Equal(["s_1.png", "s_2.png"], Directory.GetFiles(folder, "*.png").Select(f => Path.GetFileName(f)).Order().ToArray());
            var json = await File.ReadAllTextAsync(Path.Combine(folder, "session.json"));
            Assert.Contains("\"ImageName\": \"s\"", json);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task A_blank_image_name_uses_the_folder_name_and_bad_characters_are_replaced()
    {
        var root = Path.Combine(Path.GetTempPath(), "fiberimg-export-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            var settings = new AppSettingsState { SessionsRootPath = root };
            var sut = new SessionExportService(Options.Create(new CaptureOptions()), settings, NullLogger<SessionExportService>.Instance);

            var blank = await sut.SaveSessionAsync(MakeSession(DateTimeOffset.Now, Guid.NewGuid()), customName: "Trial 3", imageName: "  ");
            var bad = await sut.SaveSessionAsync(MakeSession(DateTimeOffset.Now, Guid.NewGuid()), customName: "Trial 4", imageName: "a/b:c");

            Assert.True(File.Exists(Path.Combine(blank, "Trial 3_1.png")));
            Assert.True(File.Exists(Path.Combine(bad, "a_b_c_1.png")));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void BmpWriter_TruncatesGray16ToHighByte()
    {
        var path = Path.Combine(Path.GetTempPath(), "fiberimg-export-tests", Guid.NewGuid().ToString("N") + ".bmp");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            // Two Gray16 samples: 0x03E8 (1000, high byte 0x03) and 0xFFFF (65535, high byte 0xFF).
            var pixels = new byte[] { 0xE8, 0x03, 0xFF, 0xFF };
            MonoBmpWriter.Write(path, new CameraFrame
            {
                RawPixels = pixels,
                Width = 2,
                Height = 1,
                PixelFormat = CameraPixelFormat.Gray16,
            });

            var written = File.ReadAllBytes(path);
            Assert.Equal((byte)'B', written[0]);
            Assert.Equal((byte)'M', written[1]);

            var pixelDataOffset = BinaryPrimitives.ReadUInt32LittleEndian(written.AsSpan(10));
            Assert.Equal(3, written[(int)pixelDataOffset]);
            Assert.Equal(255, written[(int)pixelDataOffset + 1]);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Theory]
    [InlineData(12, 4095, 255)]  // 12-bit full scale uses the whole byte range
    [InlineData(12, 1000, 62)]   // 1000 >> 4
    [InlineData(14, 16383, 255)]
    [InlineData(16, 65535, 255)]
    public void BmpWriter_scales_gray16_by_the_sensor_bit_depth(int bits, int sample, int expected)
    {
        var path = Path.Combine(Path.GetTempPath(), "fiberimg-export-tests", Guid.NewGuid().ToString("N") + ".bmp");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            var pixels = new byte[2];
            BinaryPrimitives.WriteUInt16LittleEndian(pixels, (ushort)sample);
            MonoBmpWriter.Write(path, new CameraFrame
            {
                RawPixels = pixels,
                Width = 1,
                Height = 1,
                PixelFormat = CameraPixelFormat.Gray16,
                SignificantBits = bits,
            });

            var written = File.ReadAllBytes(path);
            var offset = (int)BinaryPrimitives.ReadUInt32LittleEndian(written.AsSpan(10));
            Assert.Equal(expected, written[offset]);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public void BmpWriter_infers_the_depth_from_the_brightest_sample_when_the_sensor_depth_is_unknown()
    {
        var path = Path.Combine(Path.GetTempPath(), "fiberimg-export-tests", Guid.NewGuid().ToString("N") + ".bmp");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            // Brightest sample 4095 needs 12 bits, so it must map to 255 rather than a near-black 15.
            var pixels = new byte[4];
            BinaryPrimitives.WriteUInt16LittleEndian(pixels, 4095);
            BinaryPrimitives.WriteUInt16LittleEndian(pixels.AsSpan(2), 2048);
            MonoBmpWriter.Write(path, new CameraFrame { RawPixels = pixels, Width = 2, Height = 1, PixelFormat = CameraPixelFormat.Gray16 });

            var written = File.ReadAllBytes(path);
            var offset = (int)BinaryPrimitives.ReadUInt32LittleEndian(written.AsSpan(10));
            Assert.Equal(255, written[offset]);
            Assert.Equal(128, written[offset + 1]);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public void TiffWriter_PreservesGray16Samples()
    {
        var path = Path.Combine(Path.GetTempPath(), "fiberimg-export-tests", Guid.NewGuid().ToString("N") + ".tif");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            var pixels = new byte[] { 0x00, 0x00, 0xE8, 0x03 };
            MonoTiffWriter.Write(path, new CameraFrame
            {
                RawPixels = pixels,
                Width = 2,
                Height = 1,
                PixelFormat = CameraPixelFormat.Gray16,
            });

            var written = File.ReadAllBytes(path);
            Assert.Equal(0, BinaryPrimitives.ReadUInt16LittleEndian(written.AsSpan(8)));
            Assert.Equal(1000, BinaryPrimitives.ReadUInt16LittleEndian(written.AsSpan(10)));
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    private static SamplingSession MakeSession(DateTimeOffset startedAt, Guid id, int imageCount = 1)
    {
        var session = new SamplingSession
        {
            Id = id,
            StartedAt = startedAt,
            MinMm = 0,
            MaxMm = 10,
            RequestedCount = imageCount
        };
        for (var i = 1; i <= imageCount; i++)
        {
            session.Images.Add(new CapturedImage
            {
                Index = i,
                PositionMm = (i - 1) * 5,
                CapturedAt = startedAt.AddSeconds(i),
                PngBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47 },
                Keep = true
            });
        }

        return session;
    }
}
