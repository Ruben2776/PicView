using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using ImageMagick;
using PicView.Core.DebugTools;
using PicView.Core.FileHandling;
using PicView.Core.Icc;
using PicView.Core.ImageReading;
using PicView.Core.ViewModels;
using SkiaSharp;

namespace PicView.Avalonia.ImageHandling;

public static class GetImage
{
    /// <summary>
    /// Decodes a common format (JPEG, PNG, WebP, ...) with Skia, converting to the current color target.
    /// Skia reads the file itself through native, memory-mapped I/O and decodes straight into the
    /// <see cref="WriteableBitmap"/> framebuffer, so no managed buffers or extra pixel copies are made.
    /// </summary>
    public static Bitmap? GetSkBitmap(FileInfo fileInfo) => GetSkBitmap(fileInfo, ColorTransforms.Current);

    /// <summary>
    /// <see cref="GetSkBitmap(FileInfo)" /> with <paramref name="transform" />'s target. Skia can't soft-proof or
    /// use every profile; <see cref="GetImageModel" /> sends those transforms to ImageMagick, and here they convert
    /// to the target if Skia can use it, else to sRGB as without a transform.
    /// </summary>
    public static Bitmap? GetSkBitmap(FileInfo fileInfo, ColorTransform transform)
    {
        if (fileInfo is null)
        {
            DebugHelper.LogDebug(nameof(GetImage), nameof(GetSkBitmap), $"{nameof(fileInfo)} is null");
            return null;
        }

        using var codec = SKCodec.Create(fileInfo.FullName);
        if (codec is null)
        {
            // Skia could not open or recognize the file natively, let Avalonia try the stream
            return GetSkBitmapFromStream(fileInfo);
        }

        // A target color space makes Skia convert while decoding, taking untagged images as sRGB. Without a color
        // target, only an embedded non-sRGB profile needs it; Skia then copies the values as they are, which is right
        // for sRGB and untagged images and keeps them byte for byte.
        // TODO: move this conversion to the GPU at draw time (3D color table in a shader), so switching is instant and needs no re-decode. See the color management design, approach C.
        var source = codec.Info.ColorSpace;
        var target = ColorTargets.SkiaTarget(transform)
                     ?? (source is null || source.IsSrgb ? null : SKColorSpace.CreateSrgb());
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul, target);
        if (info.Width <= 0 || info.Height <= 0)
        {
            return null;
        }

        var bitmap = new WriteableBitmap(new PixelSize(info.Width, info.Height), new Vector(96, 96),
            PixelFormat.Bgra8888, AlphaFormat.Premul);

        SKCodecResult result;
        using (var framebuffer = bitmap.Lock())
        {
            result = framebuffer.RowBytes == info.RowBytes
                ? codec.GetPixels(info, framebuffer.Address)
                : SKCodecResult.InvalidParameters;
        }

        // Truncated files still show what could be decoded, matching SKBitmap.Decode
        if (result is SKCodecResult.Success or SKCodecResult.IncompleteInput)
        {
            return bitmap;
        }

        bitmap.Dispose();
        DebugHelper.LogDebug(nameof(GetImage), nameof(GetSkBitmap), $"{fileInfo.FullName}: {result}");
        return GetSkBitmapFromStream(fileInfo);
    }

    private static Bitmap? GetSkBitmapFromStream(FileInfo fileInfo)
    {
        using var stream = FileStreamUtils.GetOptimizedFileStream(fileInfo);
        return new Bitmap(stream);
    }

    /// <summary>
    /// Decodes any format ImageMagick supports, applying the EXIF orientation and converting to the color target.
    /// Falls back to Skia for common formats when ImageMagick cannot read the file.
    /// </summary>
    /// <param name="transform">The color transform to apply; null for <see cref="ColorTransforms.Current" />.</param>
    public static Bitmap? GetNonStandardBitmap(FileInfo fileInfo, MagickImage? magickImage = null,
        ColorTransform? transform = null)
    {
        transform ??= ColorTransforms.Current;
        var shouldDisposeMagickImage = magickImage is null;
        magickImage ??= new MagickImage();

        try
        {
            magickImage = MagickPerformanceReader.ReadMagickImageWithSpan(fileInfo, magickImage);
        }
        catch (Exception e)
        {
            magickImage.Dispose();
            DebugHelper.LogDebug(nameof(GetImage), nameof(GetNonStandardBitmap), e);
            return fileInfo.IsCommon() ? GetSkBitmap(fileInfo, transform) : null;
        }

        return ToOrientedBitmap(magickImage, shouldDisposeMagickImage, transform);
    }

    /// <summary>
    /// <see cref="GetNonStandardBitmap" /> wrapped for async callers; the decode itself is synchronous.
    /// </summary>
    public static ValueTask<Bitmap?> GetNonStandardBitmapAsync(FileInfo fileInfo, MagickImage? magickImage = null,
        ColorTransform? transform = null) =>
        ValueTask.FromResult(GetNonStandardBitmap(fileInfo, magickImage, transform));

    /// <summary>
    /// Decodes a camera raw file. Raw images need to be loaded by file path, else only the embedded thumbnail
    /// is read. https://github.com/Ruben2776/PicView/issues/221
    /// </summary>
    /// <param name="transform">The color transform to apply; null for <see cref="ColorTransforms.Current" />.</param>
    public static Bitmap? GetRawBitmap(FileInfo fileInfo, MagickImage? magickImage, ColorTransform? transform = null)
    {
        var shouldDisposeMagickImage = magickImage is null;
        magickImage ??= new MagickImage();
        magickImage.Read(fileInfo);
        return ToOrientedBitmap(magickImage, shouldDisposeMagickImage, transform ?? ColorTransforms.Current);
    }

    /// <inheritdoc cref="GetRawBitmap" />
    public static async ValueTask<Bitmap?> GetRawBitmapAsync(FileInfo fileInfo, MagickImage? magickImage,
        ColorTransform? transform = null)
    {
        var shouldDisposeMagickImage = magickImage is null;
        magickImage ??= new MagickImage();
        await magickImage.ReadAsync(fileInfo).ConfigureAwait(false);
        return ToOrientedBitmap(magickImage, shouldDisposeMagickImage, transform ?? ColorTransforms.Current);
    }

    /// <summary>Decodes a file holding base64 image data.</summary>
    /// <param name="transform">The color transform to apply; null for <see cref="ColorTransforms.Current" />.</param>
    public static Bitmap? GetBase64Image(FileInfo fileInfo, ColorTransform? transform = null)
    {
        try
        {
            return GetBase64Image(File.ReadAllText(fileInfo.FullName), transform);
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(GetImage), nameof(GetBase64Image), e);
            return null;
        }
    }

    /// <inheritdoc cref="GetBase64Image(FileInfo, ColorTransform)" />
    public static async ValueTask<Bitmap?> GetBase64ImageAsync(FileInfo fileInfo, CancellationToken ct = default,
        ColorTransform? transform = null)
    {
        try
        {
            var base64String = await File.ReadAllTextAsync(fileInfo.FullName, ct).ConfigureAwait(false);
            return await GetBase64ImageAsync(base64String, ct, transform).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(GetImage), nameof(GetBase64ImageAsync), e);
            return null;
        }
    }

    /// <summary>Decodes base64 image data.</summary>
    /// <param name="transform">The color transform to apply; null for <see cref="ColorTransforms.Current" />.</param>
    public static Bitmap? GetBase64Image(string base64String, ColorTransform? transform = null)
    {
        try
        {
            var base64Data = Convert.FromBase64String(base64String);
            using var magickImage = new MagickImage();
            magickImage.Quality = 100;
            magickImage.ColorSpace = ColorSpace.Transparent;

            var readSettings = new MagickReadSettings
            {
                Density = new Density(300, 300),
                BackgroundColor = MagickColors.Transparent
            };

            magickImage.Read(base64Data, readSettings);
            return ToOrientedBitmap(magickImage, dispose: false, transform ?? ColorTransforms.Current);
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(GetImage), nameof(GetBase64Image), e);
            return null;
        }
    }

    /// <summary>
    /// <see cref="GetBase64Image(string, ColorTransform)" /> for async callers; the data is already in memory, so
    /// decoding is synchronous.
    /// </summary>
    public static ValueTask<Bitmap?> GetBase64ImageAsync(string base64String, CancellationToken ct = default,
        ColorTransform? transform = null) =>
        ValueTask.FromResult(ct.IsCancellationRequested ? null : GetBase64Image(base64String, transform));

    /// <summary>Applies the EXIF orientation, converts to the color target and copies the pixels into a bitmap.</summary>
    private static WriteableBitmap ToOrientedBitmap(MagickImage magickImage, bool dispose, ColorTransform transform)
    {
        try
        {
            magickImage.AutoOrient();
            TransformToTarget(magickImage, transform);
            return MagickBitmapConverter.ToBgraWriteableBitmap(magickImage);
        }
        finally
        {
            if (dispose)
            {
                magickImage.Dispose();
            }
        }
    }

    public static MagickImage CreateAndPingMagickImage(FileInfo fileInfo)
    {
        var magickImage = new MagickImage();
        magickImage.Ping(fileInfo);
        return magickImage;
    }

    /// <summary>
    /// Converts <paramref name="image" /> from its embedded profile, through the proof when one is set, to the
    /// target, ending in RGB. With <see cref="ColorTransform.None" /> only an embedded profile is converted, to sRGB,
    /// and an untagged image is left as it is. Otherwise an untagged image is taken as
    /// <see cref="ColorProfiles.USWebCoatedSWOP" /> when it is CMYK and as sRGB when not. A step that fails is logged
    /// and ends the conversion, leaving the pixels as that step found them, or converted to sRGB when they are CMYK.
    /// </summary>
    internal static void TransformToTarget(IMagickImage<byte> image, ColorTransform transform)
    {
        var hasProfile = image.GetColorProfile() is not null;
        if (transform.IsNone && !hasProfile)
        {
            return;
        }

        // TODO: move this conversion to the GPU at draw time (3D color table in a shader), so switching is instant and needs no re-decode. See the color management design, approach C.
        try
        {
            if (!hasProfile)
            {
                SetDefaultProfile(image);
            }

            if (transform.Proof is { } proof)
            {
                image.TransformColorSpace(new ColorProfile(proof.Bytes));
            }

            image.TransformColorSpace(transform.Target is { } target
                ? new ColorProfile(target.Bytes)
                : ColorProfiles.SRGB);
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(GetImage), nameof(TransformToTarget), e);
            // A step that failed once the image was CMYK, as after a CMYK proof, must not leave CMYK pixels for the
            // bitmap converter
            if (image.ColorSpace is ColorSpace.CMYK)
            {
                ToSrgb(image);
            }
        }
    }

    private static void ToSrgb(IMagickImage<byte> image)
    {
        try
        {
            image.TransformColorSpace(ColorProfiles.SRGB);
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(GetImage), nameof(ToSrgb), e);
            // Without the profiles, ImageMagick's own conversion
            image.ColorSpace = ColorSpace.sRGB;
        }
    }

    /// <summary>Tags an untagged image with the profile its values are taken to be in.</summary>
    private static void SetDefaultProfile(IMagickImage<byte> image)
    {
        if (image.ColorSpace is ColorSpace.CMYK)
        {
            image.SetProfile(ColorProfiles.USWebCoatedSWOP);
            return;
        }

        image.SetProfile(ColorProfiles.SRGB);
    }
    
    public static WriteableBitmap? GetShellBitmap(string path, CoreViewModel core)
    {
        try
        {
            var platformService = core.PlatformService;

            var pixels = platformService.GetPixelsFromNativeImagingComponent(path, out var pixelWidth, out var pixelHeight);

            if (pixels is null || pixelWidth <= 0 || pixelHeight <= 0)
            {
                return null;
            }

            var pixelSize = new PixelSize(pixelWidth, pixelHeight);
            var bitmap = new WriteableBitmap(pixelSize, new Vector(96, 96),
                PixelFormat.Bgra8888, AlphaFormat.Premul);

            using var framebuffer = bitmap.Lock();
            Marshal.Copy(pixels, 0, framebuffer.Address,
                Math.Min(pixels.Length, framebuffer.RowBytes * pixelHeight));

            return bitmap;
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(GetImage), nameof(GetShellBitmap), e);
            return null;
        }
    }
}
