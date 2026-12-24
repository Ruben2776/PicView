using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using ImageMagick;
using PicView.Avalonia.AnimatedImage;
using PicView.Tests.Metadata;

namespace PicView.Tests.AnimatedImage;

/// <summary>
/// Pins how <see cref="PngAnimationDecoder"/> puts the frames of an animated PNG together. Pixels are premultiplied BGRA.
/// </summary>
public class PngAnimationDecoderTests : IDisposable
{
    private static readonly byte[] Transparent = [0, 0, 0, 0];
    private static readonly byte[] Red = [0, 0, 255, 255];
    private static readonly byte[] Lime = [0, 255, 0, 255];
    private static readonly byte[] Blue = [255, 0, 0, 255];

    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "PicViewPngAnimationDecoderTests_" + Guid.NewGuid());

    public PngAnimationDecoderTests()
    {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        Directory.Delete(_directory, true);
        GC.SuppressFinalize(this);
    }

    [AvaloniaFact]
    public void RenderFrame_SmallFrame_KeepsThePictureAroundIt()
    {
        var frame = Render(1, new ApngTestFrame(MagickColors.Red), new ApngTestFrame(MagickColors.Blue, 6, 6, 4, 4));

        Assert.Equal(Red, Pixel(frame, 5, 5));
        Assert.Equal(Blue, Pixel(frame, 6, 6));
        Assert.Equal(Blue, Pixel(frame, 9, 9));
        Assert.Equal(Red, Pixel(frame, 10, 10));
    }

    [AvaloniaTheory]
    [InlineData(1, new byte[] { 0, 0, 255, 255 })]
    [InlineData(0, new byte[] { 0, 0, 0, 0 })]
    public void RenderFrame_TransparentFrame_ShowsThePictureOnlyWhenDrawnOverIt(byte blend, byte[] expected)
    {
        var frame = Render(1, new ApngTestFrame(MagickColors.Red),
            new ApngTestFrame(new MagickColor(0, 0, 0, 0), 6, 6, 4, 4, Blend: blend));

        Assert.Equal(expected, Pixel(frame, 7, 7));
        Assert.Equal(Red, Pixel(frame, 0, 0));
    }

    [AvaloniaFact]
    public void RenderFrame_HalfTransparentOver_Mixes()
    {
        var frame = Render(1, new ApngTestFrame(MagickColors.Red),
            new ApngTestFrame(new MagickColor(0, 0, 255, 128), Blend: 1));

        var pixel = Pixel(frame, 8, 8);
        Assert.InRange(pixel[0], 126, 129);
        Assert.Equal(0, pixel[1]);
        Assert.InRange(pixel[2], 126, 129);
        Assert.Equal(255, pixel[3]);
    }

    [AvaloniaFact]
    public void RenderFrame_HalfTransparentFirstFrame_IsPremultiplied()
    {
        var pixel = Pixel(Render(0, new ApngTestFrame(new MagickColor(0, 0, 255, 128))), 8, 8);

        Assert.InRange(pixel[0], 127, 129);
        Assert.Equal(128, pixel[3]);
    }

    [AvaloniaTheory]
    [InlineData(1, new byte[] { 0, 0, 0, 0 })]
    [InlineData(2, new byte[] { 0, 0, 255, 255 })]
    public void RenderFrame_AfterADisposedFrame_ClearsOrRestoresOnlyItsArea(byte disposal, byte[] expected)
    {
        var frame = Render(2, new ApngTestFrame(MagickColors.Red),
            new ApngTestFrame(MagickColors.Blue, 6, 6, 4, 4, Disposal: disposal),
            new ApngTestFrame(MagickColors.Lime, 0, 0, 2, 2));

        Assert.Equal(expected, Pixel(frame, 7, 7));
        Assert.Equal(Red, Pixel(frame, 12, 12));
        Assert.Equal(Lime, Pixel(frame, 0, 0));
    }

    // The full frame hides the picture beneath it, but the next frame needs that picture back
    [AvaloniaTheory]
    [InlineData(new[] { 0, 1, 2 })]
    [InlineData(new[] { 2 })]
    [InlineData(new[] { 1, 2 })]
    public void RenderFrame_AfterAFullFrameDisposedToPrevious_ShowsThePictureBeforeIt(int[] order)
    {
        var path = Write(new ApngTestFrame(MagickColors.Red), new ApngTestFrame(MagickColors.Blue, Disposal: 2),
            new ApngTestFrame(MagickColors.Lime, 0, 0, 4, 4));

        var frame = RenderFrom(path, order);

        Assert.Equal(Lime, Pixel(frame, 0, 0));
        Assert.Equal(Red, Pixel(frame, 10, 10));
    }

    [AvaloniaFact]
    public void RenderFrame_AnyOrder_MatchesPlayingInOrder()
    {
        var path = Write(
            new ApngTestFrame(MagickColors.Red),
            new ApngTestFrame(MagickColors.Blue, 2, 2, 8, 8, Disposal: 2, Blend: 1),
            new ApngTestFrame(new MagickColor(0, 255, 0, 128), 4, 4, 8, 8, Disposal: 1, Blend: 1),
            // Nothing before this one can be seen in it
            new ApngTestFrame(MagickColors.Yellow, Disposal: 0, Blend: 0),
            new ApngTestFrame(MagickColors.Blue, 0, 0, 5, 5, Disposal: 2),
            new ApngTestFrame(new MagickColor(255, 0, 0, 100), 3, 3, 10, 10, Blend: 1),
            // Clears the whole picture behind it, so the last one stands alone too
            new ApngTestFrame(MagickColors.Cyan, Disposal: 1, Blend: 1),
            new ApngTestFrame(MagickColors.Lime, 1, 1, 3, 3, Blend: 1));

        var inOrder = Enumerable.Range(0, 8).Select(index => RenderFrom(path, Enumerable.Range(0, index + 1))).ToArray();
        // All differ, so a wrong frame cannot pass for the right one
        Assert.Equal(8, inOrder.Select(Convert.ToHexString).Distinct(StringComparer.Ordinal).Count());

        int[] order = [7, 6, 5, 4, 3, 2, 1, 0, 3, 5, 1, 1, 7, 2, 4];
        using var stream = File.OpenRead(path);
        using var decoder = new PngAnimationDecoder(stream);
        using var target = Target(decoder);
        foreach (var index in order)
        {
            decoder.RenderFrame(index, target);
            Assert.Equal(inOrder[index], Pixels(target));
        }
    }

    // The expected pixels are put together here on their own, so a rule the decoder gets wrong cannot agree with itself
    [AvaloniaFact]
    public void RenderFrame_RandomAnimations_FollowTheRulesOfTheFormat()
    {
        const int animations = 150;
        var random = new Random(1);
        for (var animation = 0; animation < animations; animation++)
        {
            var frames = RandomFrames(random);
            var expected = Compose(frames);
            using var stream = File.OpenRead(Write(frames));
            using var decoder = new PngAnimationDecoder(stream);
            using var target = Target(decoder);
            var order = Enumerable.Range(0, frames.Length)
                .Concat(Enumerable.Range(0, 8).Select(_ => random.Next(frames.Length))).ToArray();
            foreach (var index in order)
            {
                decoder.RenderFrame(index, target);
                Assert.True(expected[index].AsSpan().SequenceEqual(Pixels(target)),
                    $"Animation {animation}, frame {index}: {string.Join(" | ", frames.Select(frame => frame.ToString()))}");
            }
        }
    }

    private static ApngTestFrame[] RandomFrames(Random random)
    {
        MagickColor[] colors = [MagickColors.Red, MagickColors.Lime, MagickColors.Blue, new(0, 0, 0, 0)];
        var frames = new ApngTestFrame[random.Next(2, 7)];
        for (var i = 0; i < frames.Length; i++)
        {
            var color = colors[random.Next(colors.Length)];
            var disposal = (byte)random.Next(3);
            var blend = (byte)random.Next(2);
            if (i is 0 || random.Next(2) is 0)
            {
                frames[i] = new ApngTestFrame(color, Disposal: disposal, Blend: blend);
                continue;
            }

            var x = random.Next(12);
            var y = random.Next(12);
            frames[i] = new ApngTestFrame(color, x, y, (uint)random.Next(1, 17 - x), (uint)random.Next(1, 17 - y),
                Disposal: disposal, Blend: blend);
        }

        return frames;
    }

    /// <summary>The picture at each frame. Every color is opaque or fully transparent, so nothing has to be mixed.</summary>
    private static byte[][] Compose(ApngTestFrame[] frames)
    {
        var pictures = new byte[frames.Length][];
        var canvas = new byte[16 * 16 * 4];
        for (var i = 0; i < frames.Length; i++)
        {
            var frame = frames[i];
            var before = canvas.ToArray();
            var color = frame.Color;
            byte[] pixel = [(byte)color.B, (byte)color.G, (byte)color.R, (byte)color.A];
            if (frame.Blend is 0 || color.A > 0)
            {
                Fill(canvas, frame, pixel);
            }

            pictures[i] = canvas.ToArray();
            if (frame.Disposal is 1)
            {
                Fill(canvas, frame, Transparent);
            }
            else if (frame.Disposal is 2)
            {
                canvas = before;
            }
        }

        return pictures;
    }

    private static void Fill(byte[] canvas, ApngTestFrame frame, byte[] pixel)
    {
        for (var y = frame.Y; y < frame.Y + frame.Height; y++)
        {
            for (var x = frame.X; x < frame.X + frame.Width; x++)
            {
                pixel.CopyTo(canvas, (y * 16 + x) * 4);
            }
        }
    }

    [AvaloniaFact]
    public void RenderFrame_PaletteWithTransparency_Decodes()
    {
        var path = Path.Combine(_directory, "palette.png");
        AnimatedTestFiles.WriteApng(path,
            [new ApngTestFrame(MagickColors.Red), new ApngTestFrame(new MagickColor(0, 0, 0, 0), 6, 6, 4, 4)],
            usePalette: true);

        var frame = RenderFrom(path, [0, 1]);

        Assert.Equal(Red, Pixel(frame, 0, 0));
        Assert.Equal(Transparent, Pixel(frame, 7, 7));
    }

    // A frame that fails must not leave its half-drawn picture for the ones after it to build on
    [AvaloniaFact]
    public void RenderFrame_DamagedFrame_ThrowsAndTheOthersStillDraw()
    {
        var path = Write(new ApngTestFrame(MagickColors.Red), new ApngTestFrame(MagickColors.Blue, 6, 6, 4, 4),
            new ApngTestFrame(MagickColors.Lime));
        var bytes = File.ReadAllBytes(path);
        var data = bytes.AsSpan().IndexOf("fdAT"u8) + 8;
        bytes.AsSpan(data, 6).Fill(0xFF);
        File.WriteAllBytes(path, bytes);

        using var stream = File.OpenRead(path);
        using var decoder = new PngAnimationDecoder(stream);
        using var target = Target(decoder);
        decoder.RenderFrame(0, target);

        Assert.Throws<InvalidDataException>(() => decoder.RenderFrame(1, target));
        decoder.RenderFrame(2, target);
        Assert.Equal(Lime, Pixel(Pixels(target), 7, 7));
        decoder.RenderFrame(0, target);
        Assert.Equal(Red, Pixel(Pixels(target), 7, 7));
    }

    private byte[] Render(int index, params ApngTestFrame[] frames) =>
        RenderFrom(Write(frames), Enumerable.Range(0, index + 1));

    private static byte[] RenderFrom(string path, IEnumerable<int> order)
    {
        using var stream = File.OpenRead(path);
        using var decoder = new PngAnimationDecoder(stream);
        using var target = Target(decoder);
        foreach (var index in order)
        {
            decoder.RenderFrame(index, target);
        }

        return Pixels(target);
    }

    private string Write(params ApngTestFrame[] frames)
    {
        var path = Path.Combine(_directory, "animated.png");
        AnimatedTestFiles.WriteApng(path, frames);
        return path;
    }

    private static WriteableBitmap Target(PngAnimationDecoder decoder) =>
        new(decoder.Size, new Vector(96, 96), PixelFormat.Bgra8888, decoder.AlphaFormat);

    private static byte[] Pixels(WriteableBitmap bitmap)
    {
        using var buffer = bitmap.Lock();
        var pixels = new byte[16 * 16 * 4];
        for (var y = 0; y < 16; y++)
        {
            Marshal.Copy(buffer.Address + y * buffer.RowBytes, pixels, y * 16 * 4, 16 * 4);
        }

        return pixels;
    }

    private static byte[] Pixel(byte[] pixels, int x, int y) => pixels.AsSpan((y * 16 + x) * 4, 4).ToArray();
}
