using ImageMagick;
using PicView.Core.ImageDecoding;
using PicView.Tests.Metadata;
using SkiaSharp;

namespace PicView.Tests.AnimatedImage;

public class ApngFileTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "PicViewApngFileTests_" + Guid.NewGuid());

    public ApngFileTests()
    {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        Directory.Delete(_directory, true);
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void Read_Frames_ReportsAreaDurationDisposalAndBlend()
    {
        var file = Read(Write(
            new ApngTestFrame(MagickColors.Red),
            new ApngTestFrame(MagickColors.Blue, 4, 6, 8, 5, 1, 24, Disposal: 2, Blend: 1)));

        Assert.Equal((16, 16), (file.Width, file.Height));
        Assert.Equal(2, file.Frames.Count);
        var frame = file.Frames[1];
        Assert.Equal((4, 6, 8, 5), (frame.X, frame.Y, frame.Width, frame.Height));
        Assert.Equal(TimeSpan.FromSeconds(1 / 24d), frame.Duration);
        Assert.Equal(ApngDisposal.Previous, frame.Disposal);
        Assert.Equal(ApngBlend.Over, frame.Blend);
        Assert.Equal(ApngDisposal.None, file.Frames[0].Disposal);
        Assert.Equal(ApngBlend.Source, file.Frames[0].Blend);
    }

    [Theory]
    [InlineData(5, 0, 50)]
    [InlineData(0, 100, 0)]
    public void Read_Delay_DenominatorOfZeroCountsHundredths(ushort numerator, ushort denominator, int milliseconds)
    {
        var file = Read(Write(new ApngTestFrame(MagickColors.Red, DelayNumerator: numerator,
            DelayDenominator: denominator)));

        Assert.Equal(TimeSpan.FromMilliseconds(milliseconds), file.Frames[0].Duration);
    }

    // There is nothing before the first frame to go back to
    [Fact]
    public void Read_FirstFrameDisposedToPrevious_IsBackground()
    {
        var file = Read(Write(new ApngTestFrame(MagickColors.Red, Disposal: 2), new ApngTestFrame(MagickColors.Blue)));

        Assert.Equal(ApngDisposal.Background, file.Frames[0].Disposal);
    }

    [Fact]
    public void Read_StillBeforeTheFirstFrameControl_IsNoFrame()
    {
        var path = Path.Combine(_directory, "hidden.png");
        AnimatedTestFiles.WriteApng(path, [new ApngTestFrame(MagickColors.Red), new ApngTestFrame(MagickColors.Blue)],
            hiddenStill: MagickColors.Lime);

        using var stream = File.OpenRead(path);
        var file = ApngFile.Read(stream);

        Assert.Equal(2, file.Frames.Count);
        using var first = Decode(file, 0);
        Assert.Equal(SKColors.Red, first.GetPixel(8, 8));
    }

    [Fact]
    public void WriteFrame_LaterFrame_IsAPngOfItsOwnSize()
    {
        using var stream = File.OpenRead(Write(new ApngTestFrame(MagickColors.Red),
            new ApngTestFrame(MagickColors.Blue, 4, 6, 8, 5)));

        using var frame = Decode(ApngFile.Read(stream), 1);

        Assert.Equal((8, 5), (frame.Width, frame.Height));
        Assert.Equal(SKColors.Blue, frame.GetPixel(7, 4));
    }

    [Fact]
    public void WriteFrame_AfterALongerFrame_LeavesNoOldBytes()
    {
        using var stream = File.OpenRead(Write(new ApngTestFrame(MagickColors.Red),
            new ApngTestFrame(MagickColors.Blue, 4, 6, 1, 1)));
        var file = ApngFile.Read(stream);
        using var destination = new MemoryStream();
        using var expected = new MemoryStream();

        file.WriteFrame(1, expected);
        file.WriteFrame(0, destination);
        Assert.True(destination.Length > expected.Length);
        file.WriteFrame(1, destination);

        Assert.Equal(expected.ToArray(), destination.ToArray());
    }

    [Fact]
    public void Read_CutShortInTheLastFrame_KeepsTheWholeFrames()
    {
        var path = Write(new ApngTestFrame(MagickColors.Red), new ApngTestFrame(MagickColors.Lime),
            new ApngTestFrame(MagickColors.Blue));
        // The 12 bytes of IEND, then the CRC and one byte of the last frame's data
        Cut(path, 17);

        Assert.Equal(2, Read(path).Frames.Count);
    }

    [Theory]
    [InlineData(12, 0, 8u, 16u)]
    [InlineData(0, 12, 16u, 8u)]
    [InlineData(0, 0, 0u, 16u)]
    [InlineData(int.MaxValue, 0, uint.MaxValue, 16u)]
    public void Read_FrameOutsideTheCanvas_KeepsTheFramesBefore(int x, int y, uint width, uint height)
    {
        var path = Write(new ApngTestFrame(MagickColors.Red), new ApngTestFrame(MagickColors.Lime),
            new ApngTestFrame(MagickColors.Blue));
        SetLastFrameArea(path, x, y, width, height);

        Assert.Equal(2, Read(path).Frames.Count);
    }

    [Fact]
    public void Read_NoWholeFrame_Throws()
    {
        var path = Write(new ApngTestFrame(MagickColors.Red));
        Cut(path, 17);

        Assert.Throws<InvalidDataException>(() => Read(path));
    }

    [Fact]
    public void Read_StillPng_Throws()
    {
        var path = Path.Combine(_directory, "still.png");
        using (var image = new MagickImage(MagickColors.Red, 16, 16))
        {
            image.Write(path, MagickFormat.Png);
        }

        Assert.Throws<InvalidDataException>(() => Read(path));
    }

    [Fact]
    public void Read_NotAPng_Throws()
    {
        var path = Path.Combine(_directory, "text.png");
        File.WriteAllText(path, "not a png at all");

        Assert.Throws<InvalidDataException>(() => Read(path));
    }

    private static ApngFile Read(string path)
    {
        using var stream = File.OpenRead(path);
        return ApngFile.Read(stream);
    }

    private static SKBitmap Decode(ApngFile file, int index)
    {
        using var png = new MemoryStream();
        file.WriteFrame(index, png);
        return SKBitmap.Decode(png.ToArray());
    }

    private static void Cut(string path, int bytes)
    {
        using var stream = File.OpenWrite(path);
        stream.SetLength(stream.Length - bytes);
    }

    private static void SetLastFrameArea(string path, int x, int y, uint width, uint height)
    {
        var bytes = File.ReadAllBytes(path);
        // The type, then the sequence number, then the size and position
        var area = bytes.AsSpan(bytes.AsSpan().LastIndexOf("fcTL"u8) + 8);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(area, width);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(area[4..], height);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(area[8..], x);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(area[12..], y);
        File.WriteAllBytes(path, bytes);
    }

    private string Write(params ApngTestFrame[] frames)
    {
        var path = Path.Combine(_directory, "animated.png");
        AnimatedTestFiles.WriteApng(path, frames);
        return path;
    }
}
