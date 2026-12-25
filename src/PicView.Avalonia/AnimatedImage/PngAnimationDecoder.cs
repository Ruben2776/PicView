using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using PicView.Core.ImageDecoding;
using SkiaSharp;

namespace PicView.Avalonia.AnimatedImage;

/// <summary>
///     Decodes an animated PNG as it plays. Skia and ImageMagick read only the first image of one, so the frames are
///     handed to Skia one at a time, each as a PNG of its own (<see cref="ApngFile" />), and put together here.
///     <para>
///         Most frames hold only what changed and build on the ones before. The next frame in playing order is drawn on
///         the picture kept from the last one; any other is reached from the nearest frame that stands alone.
///     </para>
/// </summary>
internal sealed unsafe class PngAnimationDecoder : IAnimationDecoder
{
    private const int BytesPerPixel = 4;

    /// <summary>The picture as the last frame drawn left it, before that frame is disposed of.</summary>
    private readonly SKBitmap _canvas;

    private readonly ApngFile _file;

    /// <summary>The standalone PNG of the frame being decoded.</summary>
    private readonly MemoryStream _png = new();

    private int _lastIndex = -1;

    /// <summary>What was under a frame that is to be taken away again. Made when the first such frame comes.</summary>
    private SKBitmap? _beneath;

    /// <summary>A frame to draw over the picture. Made when the first such frame comes.</summary>
    private SKBitmap? _over;

    public PngAnimationDecoder(Stream stream)
    {
        AnimationDecoders.PrepareStream(stream);

        _file = ApngFile.Read(stream);
        Size = new PixelSize(_file.Width, _file.Height);
        FrameDurations = _file.Frames.Select(frame => frame.Duration).ToArray();
        _canvas = NewBitmap();
    }

    public PixelSize Size { get; }

    public AlphaFormat AlphaFormat => AlphaFormat.Premul;

    public IReadOnlyList<TimeSpan> FrameDurations { get; }

    public void RenderFrame(int index, WriteableBitmap target)
    {
        if (index < 0 || index >= FrameDurations.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, "The frame does not exist.");
        }

        if (index != _lastIndex)
        {
            var start = index;
            while (start != _lastIndex + 1 && !StandsAlone(start))
            {
                start--;
            }

            // A frame that fails leaves a picture no other can build on
            _lastIndex = -1;
            for (var i = start; i <= index; i++)
            {
                Draw(i);
            }

            _lastIndex = index;
        }

        CopyTo(target);
    }

    public void Dispose()
    {
        _canvas.Dispose();
        _beneath?.Dispose();
        _over?.Dispose();
        _png.Dispose();
    }

    /// <summary>
    ///     Whether nothing drawn before the frame is needed: it replaces the whole picture and does not bring the one
    ///     before it back, or the frame before it clears the whole picture behind itself.
    /// </summary>
    private bool StandsAlone(int index)
    {
        if (index is 0)
        {
            return true;
        }

        var frame = _file.Frames[index];
        var previous = _file.Frames[index - 1];
        return (CoversCanvas(frame) && frame.Blend is ApngBlend.Source &&
                frame.Disposal is not ApngDisposal.Previous) ||
               (CoversCanvas(previous) && previous.Disposal is ApngDisposal.Background);
    }

    private bool CoversCanvas(ApngFrame frame) => frame.Width == Size.Width && frame.Height == Size.Height;

    /// <summary>
    ///     Disposes of the frame before and draws this one. The canvas has to hold the frame before, unless this one
    ///     stands alone.
    /// </summary>
    private void Draw(int index)
    {
        var frame = _file.Frames[index];
        if (StandsAlone(index))
        {
            _canvas.Erase(SKColors.Transparent);
        }
        else
        {
            DisposeOf(_file.Frames[index - 1]);
        }

        if (frame.Disposal is ApngDisposal.Previous)
        {
            _beneath ??= NewBitmap();
            CopyArea(_canvas, _beneath, frame);
        }

        if (frame.Blend is ApngBlend.Source)
        {
            Decode(index, AddressOf(_canvas, frame.X, frame.Y), _canvas.RowBytes);
            return;
        }

        _over ??= NewBitmap();
        Decode(index, _over.GetPixels(), _over.RowBytes);
        using var image = SKImage.FromPixels(_over.Info.WithSize(frame.Width, frame.Height), _over.GetPixels(),
            _over.RowBytes);
        using var painter = new SKCanvas(_canvas);
        painter.DrawImage(image, frame.X, frame.Y);
    }

    private void DisposeOf(ApngFrame frame)
    {
        switch (frame.Disposal)
        {
            case ApngDisposal.Background:
                for (var y = frame.Y; y < frame.Y + frame.Height; y++)
                {
                    new Span<byte>((void*)AddressOf(_canvas, frame.X, y), frame.Width * BytesPerPixel).Clear();
                }

                break;
            case ApngDisposal.Previous when _beneath is not null:
                CopyArea(_beneath, _canvas, frame);
                break;
        }
    }

    /// <summary>
    ///     Decodes the frame alone, premultiplied, to <paramref name="address" />.
    /// </summary>
    /// <exception cref="InvalidDataException">The frame could not be decoded whole.</exception>
    private void Decode(int index, IntPtr address, int rowBytes)
    {
        var frame = _file.Frames[index];
        _file.WriteFrame(index, _png);

        fixed (byte* png = _png.GetBuffer())
        {
            using var data = SKData.Create((IntPtr)png, (int)_png.Length);
            using var codec = SKCodec.Create(data);
            if (codec is null || codec.Info.Width != frame.Width || codec.Info.Height != frame.Height)
            {
                throw new InvalidDataException($"Could not read frame {index} of {FrameDurations.Count}.");
            }

            // The colors are converted as they are for a still PNG (GetImage.GetSkBitmap)
            var source = codec.Info.ColorSpace;
            using var colorSpace = source is null || source.IsSrgb ? null : SKColorSpace.CreateSrgb();
            var info = _canvas.Info.WithSize(frame.Width, frame.Height).WithColorSpace(colorSpace);
            if (codec.GetPixels(info, address, rowBytes, SKCodecOptions.Default) is not SKCodecResult.Success)
            {
                throw new InvalidDataException($"Could not decode frame {index} of {FrameDurations.Count}.");
            }
        }
    }

    private void CopyTo(WriteableBitmap target)
    {
        using var frameBuffer = target.Lock();
        var height = Math.Min(Size.Height, frameBuffer.Size.Height);
        var bytes = (long)Math.Min(Size.Width, frameBuffer.Size.Width) * BytesPerPixel;
        for (var y = 0; y < height; y++)
        {
            Buffer.MemoryCopy(
                (void*)AddressOf(_canvas, 0, y),
                (byte*)frameBuffer.Address + (long)y * frameBuffer.RowBytes,
                frameBuffer.RowBytes,
                bytes);
        }
    }

    /// <summary>Copies the area of <paramref name="frame" /> between two bitmaps of the picture's size.</summary>
    private static void CopyArea(SKBitmap source, SKBitmap destination, ApngFrame frame)
    {
        var bytes = (long)frame.Width * BytesPerPixel;
        for (var y = frame.Y; y < frame.Y + frame.Height; y++)
        {
            Buffer.MemoryCopy((void*)AddressOf(source, frame.X, y), (void*)AddressOf(destination, frame.X, y), bytes,
                bytes);
        }
    }

    private static IntPtr AddressOf(SKBitmap bitmap, int x, int y) =>
        bitmap.GetPixels() + (nint)((long)y * bitmap.RowBytes + (long)x * BytesPerPixel);

    private SKBitmap NewBitmap() =>
        new(new SKImageInfo(Size.Width, Size.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
}
