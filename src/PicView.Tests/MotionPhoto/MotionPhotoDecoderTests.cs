using System.Runtime.InteropServices;
using PicView.Avalonia.MotionPhoto;

namespace PicView.Tests.MotionPhoto;

/// <summary>
/// Integration tests for the statically-linked picview-ffmpeg decoder. These load the
/// bundled native library and decode a small committed H.264 sample, so they exercise
/// the real demux/decode/scale pipeline end to end. They are skipped automatically
/// when the native library has not been built (Build\Build-FFmpegNative.ps1).
/// </summary>
public class MotionPhotoDecoderTests
{
    private static string NativeLibraryPath
    {
        get
        {
            var architecture = RuntimeInformation.ProcessArchitecture is Architecture.Arm64 ? "arm64" : "x64";
            var (system, library) = OperatingSystem.IsWindows() ? ("win", "picview-ffmpeg.dll")
                : OperatingSystem.IsMacOS() ? ("osx", "libpicviewffmpeg.dylib")
                : ("linux", "libpicviewffmpeg.so");
            var ridPath = Path.Combine(AppContext.BaseDirectory, "plugins", "ffmpeg", $"{system}-{architecture}",
                library);
            if (File.Exists(ridPath))
            {
                return ridPath;
            }

            var directPath = Path.Combine(AppContext.BaseDirectory, "plugins", "ffmpeg", library);
            if (File.Exists(directPath))
            {
                return directPath;
            }

            return ridPath;
        }
    }

    private static string SampleVideoPath => Path.Combine(
        AppContext.BaseDirectory, "MotionPhoto", "Samples", "sample_h264.mp4");

    private static void SkipUnlessNativeAvailable()
    {
        if (!File.Exists(NativeLibraryPath))
        {
            Assert.Skip("picview-ffmpeg native library not built; run Build\\Build-FFmpegNative.ps1");
        }
    }

    [Fact]
    public void FFmpegService_TryInitialize_WhenLibraryPresent_ReturnsTrue()
    {
        SkipUnlessNativeAvailable();
        Assert.True(FFmpegService.TryInitialize());
    }
    
    [Fact]
    public void Decoder_CreateAndDecodeSampleVideo_ProducesBgraFrames()
    {
        SkipUnlessNativeAvailable();
        if (!File.Exists(SampleVideoPath))
        {
            Assert.Skip("sample video missing");
        }

        using var stream = File.OpenRead(SampleVideoPath);
        var decoder = MotionPhotoDecoder.Create(stream);
        Assert.NotNull(decoder);
        Assert.True(decoder!.Width > 0);
        Assert.True(decoder.Height > 0);

        var frames = new List<(IntPtr buffer, int byteCount)>();
        var frameReady = new ManualResetEventSlim(false);
        var finished = new ManualResetEventSlim(false);
        var failed = false;

        decoder.FrameReady += (index, buffer, byteCount, width, height) =>
        {
            frames.Add((buffer, byteCount));
            Assert.Equal(width * height * 4, byteCount);
            decoder.ReleaseBuffer(index);
        };
        decoder.Ended += (_, _) => finished.Set();
        decoder.Failed += (_, _) =>
        {
            failed = true;
            finished.Set();
        };

        decoder.Play();
        Assert.True(finished.Wait(TimeSpan.FromSeconds(20)), "playback did not finish in time");
        Assert.False(failed, "decoding failed");
        Assert.True(frames.Count > 0, "no frames decoded");
        Assert.All(frames, f => Assert.True(f.byteCount > 0));

        decoder.Dispose();
    }

    /// <summary>
    /// FFmpeg keeps the read/seek callback pointers for the whole session. Forcing a
    /// collection mid-playback catches a regression where the delegates are only held
    /// by locals: the native side would then call a collected delegate and crash.
    /// </summary>
    [Fact]
    public void Decoder_GarbageCollectedDuringPlayback_KeepsReadingToEnd()
    {
        SkipUnlessNativeAvailable();
        if (!File.Exists(SampleVideoPath))
        {
            Assert.Skip("sample video missing");
        }

        using var stream = File.OpenRead(SampleVideoPath);
        using var decoder = MotionPhotoDecoder.Create(stream);
        Assert.NotNull(decoder);

        var frameCount = 0;
        var firstFrames = new ManualResetEventSlim(false);
        var finished = new ManualResetEventSlim(false);
        var failed = false;

        decoder!.FrameReady += (index, _, _, _, _) =>
        {
            if (Interlocked.Increment(ref frameCount) == 3)
            {
                firstFrames.Set();
            }

            decoder.ReleaseBuffer(index);
        };
        decoder.Ended += (_, _) => finished.Set();
        decoder.Failed += (_, _) =>
        {
            failed = true;
            finished.Set();
        };

        decoder.Play();
        Assert.True(firstFrames.Wait(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken), "no frames decoded");

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.True(finished.Wait(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken), "playback did not finish in time");
        Assert.False(failed, "decoding failed after a garbage collection");
        Assert.True(frameCount > 3, "no frames decoded after the garbage collection");
    }

    [Fact]
    public void Decoder_CreateOnNonVideoStream_ReturnsNull()
    {
        SkipUnlessNativeAvailable();

        using var stream = new MemoryStream(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 });
        var decoder = MotionPhotoDecoder.Create(stream);
        Assert.Null(decoder);
    }
}
