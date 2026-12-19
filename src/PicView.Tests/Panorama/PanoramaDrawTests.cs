using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Platform;
using PicView.Avalonia.Panorama;
using PicView.Core.Panorama;
using PicView.Tests.UI;
using SkiaSharp;

namespace PicView.Tests.Panorama;

/// <summary>
/// The sphere is drawn by an SkSL shader that reads the texture, through the compositor. A 9x4 texture whose every
/// column has its own grey shows which column a pixel of the view reads.
/// </summary>
[Collection("Sequential")]
public class PanoramaDrawTests
{
    private const int TextureWidth = 9;
    private const int TextureHeight = 4;
    private const int Side = 32;

    public PanoramaDrawTests()
    {
        SetDefaults();
    }

    [AvaloniaFact]
    public void Render_YawZero_CenterShowsMiddleColumn()
    {
        var frame = RenderSphere(Info(yaw: 0, pitch: 0));

        // The center of the view is a little right of the sphere's middle, at x ≈ 4.5: column 4
        var (r, g, b) = frame.At(16, 16);
        TestContext.Current.TestOutputHelper?.WriteLine($"Center at yaw 0: ({r}, {g}, {b})");
        Assert.InRange(r, 104, 116);
        Assert.InRange(g, 104, 116);
        Assert.InRange(b, 104, 116);
    }

    [AvaloniaFact]
    public void Render_YawHalfTurn_CenterShowsSeam()
    {
        var frame = RenderSphere(Info(yaw: 180, pitch: 0));

        // Behind the viewer the last column and the first one meet, and the filter blends them
        var (r, g, b) = frame.At(16, 16);
        TestContext.Current.TestOutputHelper?.WriteLine($"Center at yaw 180: ({r}, {g}, {b})");
        Assert.InRange(r, 31, 189);
        Assert.DoesNotContain(frame.Pixels, IsBlack);
    }

    [AvaloniaFact]
    public void Render_FullSphere_FillsEveryPixel()
    {
        var frame = RenderSphere(Info(yaw: 33, pitch: 10));

        Assert.DoesNotContain(frame.Pixels, IsBlack);
    }

    [AvaloniaFact]
    public void Render_CroppedPanorama_OutsideIsBlack()
    {
        // A quarter of the sphere, from 130° to 220° of it, seen from behind: none of it is in view
        var info = Info(yaw: 180, pitch: 0) with { FullWidth = 36, CropLeft = 13 };

        var frame = RenderSphere(info);

        Assert.Equal(((byte)0, (byte)0, (byte)0), frame.At(16, 16));
        Assert.Equal(((byte)0, (byte)0, (byte)0), frame.At(0, 16));
        Assert.Equal(((byte)0, (byte)0, (byte)0), frame.At(31, 16));
    }

    [AvaloniaFact]
    public void Render_FullHeightLookingUp_PoleIsNotDark()
    {
        // A sphere that spans every latitude shows its top row up to the pole, rather than fading it to black
        var frame = RenderSphere(Info(yaw: 0, pitch: 85), verticalFov: 15);

        Assert.DoesNotContain(frame.Pixels, IsBlack);
    }

    [AvaloniaFact]
    public void Render_PartialLatitudesLookingUp_SkyIsBlack()
    {
        // The middle half of the sphere's latitudes, 45° either side of the horizon: the sky is not in the image
        var info = Info(yaw: 0, pitch: 85) with { FullHeight = 8, CropTop = 2 };

        var frame = RenderSphere(info, verticalFov: 15);

        Assert.Equal(((byte)0, (byte)0, (byte)0), frame.At(16, 16));
    }

    [AvaloniaFact]
    public void Render_NoTexture_DrawsNothing()
    {
        var control = new PanoramaControl();
        var window = Show(control, Side, Side);

        var frame = Capture(window);
        window.Close();

        Assert.Equal(((byte)0, (byte)0, (byte)0), frame.At(16, 16));
    }

    [AvaloniaFact]
    public void Render_SoftwareWhileMoving_FillsEveryPixel()
    {
        // The headless renderer is a software one, so a moving view is shaded at half size and stretched
        var control = new PanoramaControl();
        var window = Show(control, Side, Side);
        var texture = Columns(Info(yaw: 33, pitch: 10));
        control.SetTexture(texture);
        texture.Release();
        window.UpdateLayout();
        control.Zoom(0.9);
        Assert.True(control.IsMoving);

        var frame = Capture(window);
        control.ClearTexture();
        window.Close();

        Assert.DoesNotContain(frame.Pixels, IsBlack);
    }

    [AvaloniaFact]
    public void Render_SoftwareMovingAndSettled_DrawDifferentlyButBothFill()
    {
        var control = new PanoramaControl();
        var window = Show(control, Side, Side);
        var texture = Columns(Info(yaw: 33, pitch: 10));
        control.SetTexture(texture);
        texture.Release();
        window.UpdateLayout();
        control.Zoom(0.9);
        Assert.True(control.IsMoving);
        var moving = Capture(window);

        control.SettleNow();
        var settled = Capture(window);
        control.ClearTexture();
        window.Close();

        Assert.DoesNotContain(moving.Pixels, IsBlack);
        Assert.DoesNotContain(settled.Pixels, IsBlack);
        // Only the half-size path blurs the sharp frame, so they differ if, and only if, the moving one took it
        Assert.NotEqual(settled.Pixels, moving.Pixels);
    }

    [AvaloniaFact]
    public void DrawOperation_IsMovingDiffers_NotEqual()
    {
        var texture = Columns(Info(yaw: 0, pitch: 0));
        var bounds = new global::Avalonia.Rect(0, 0, Side, Side);
        var camera = PanoramaCamera.FromDegrees(0, 0, 90);
        using var still = new PanoramaDrawOperation(bounds, texture, camera, isMoving: false);
        using var moving = new PanoramaDrawOperation(bounds, texture, camera, isMoving: true);
        using var movingToo = new PanoramaDrawOperation(bounds, texture, camera, isMoving: true);
        texture.Release();

        Assert.False(still.Equals(moving));
        Assert.True(moving.Equals(movingToo));
    }

    [AvaloniaFact]
    public void Compile_InvalidSource_ReturnsNull() =>
        Assert.Null(PanoramaShader.Compile("not sksl"));

    [AvaloniaFact]
    public void SetTexture_AfterLayout_RaisesViewChangedWithFittedFov()
    {
        var control = new PanoramaControl();
        var window = Show(control, 64, 32);
        var reported = new List<double>();
        control.ViewChanged += (_, _) => reported.Add(control.VerticalFovDegrees);
        var texture = Columns(Info(yaw: 0, pitch: 0));

        control.SetTexture(texture);
        texture.Release();
        Capture(window);

        var expected = PanoramaGeometry.ClampVerticalFov(PanoramaGeometry.VerticalFovForHorizontal(90, 2.0));
        Assert.NotEmpty(reported);
        Assert.Equal(expected, reported[^1], 6);
        Assert.Equal(expected, control.VerticalFovDegrees, 6);
        control.ClearTexture();
        window.Close();
    }

    [AvaloniaFact]
    public void RotateStep_WhileAutoRotating_KeepsOneFrameRequested()
    {
        var control = new PanoramaControl();
        var window = Show(control, Side, Side);
        var texture = Columns(Info(yaw: 0, pitch: 0));
        control.SetTexture(texture);
        texture.Release();

        control.ToggleAutoRotate();
        control.RotateStep(10, 0);
        control.RotateStep(-10, 5);
        control.RotateStep(0, -5);
        control.ToggleAutoRotate();
        control.ToggleAutoRotate();

        Assert.True(control.IsAutoRotating);
        Assert.Equal(1, control.PendingFrameRequests);
        control.ClearTexture();
        window.Close();
    }

    [AvaloniaFact]
    public async Task RotateStep_LeftAlone_SettlesAndStopsAskingForFrames()
    {
        var control = new PanoramaControl();
        var window = Show(control, Side, Side);
        var texture = Columns(Info(yaw: 0, pitch: 0));
        control.SetTexture(texture);
        texture.Release();
        window.UpdateLayout();

        control.RotateStep(10, 0);
        Assert.True(control.IsMoving);
        Assert.Equal(1, control.PendingFrameRequests);

        // The animation frames alone end the moving state once the view has held still, with no frame left asked for
        await TabViewsHarness.WaitUntilAsync(() => !control.IsMoving && control.PendingFrameRequests == 0);
        control.ClearTexture();
        window.Close();
    }

    [AvaloniaFact]
    public void ToggleAutoRotate_NoTexture_NextTextureDoesNotDrift()
    {
        var control = new PanoramaControl();
        var window = Show(control, Side, Side);

        // As Space did while the sphere was still loading
        control.ToggleAutoRotate();
        var texture = Columns(Info(yaw: 0, pitch: 0));
        control.SetTexture(texture);
        texture.Release();

        Assert.False(control.IsAutoRotating);
        Assert.Equal(0, control.PendingFrameRequests);
        control.ClearTexture();
        window.Close();
    }

    #region Helpers

    private static bool IsBlack((byte R, byte G, byte B) pixel) => pixel is { R: < 20, G: < 20, B: < 20 };

    private static PanoramaInfo Info(double yaw, double pitch) => new()
    {
        Source = PanoramaSource.XmpMetadata,
        Width = TextureWidth,
        Height = TextureHeight,
        FullWidth = TextureWidth,
        FullHeight = TextureHeight,
        InitialHorizontalFov = 90,
        PoseHeading = yaw,
        PosePitch = pitch
    };

    /// <summary>A texture whose column x is the grey <c>30 + 20x</c>, so no column is black.</summary>
    private static PanoramaTexture Columns(PanoramaInfo info)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(TextureWidth, TextureHeight, SKColorType.Bgra8888,
            SKAlphaType.Premul));
        for (var y = 0; y < TextureHeight; y++)
        {
            for (var x = 0; x < TextureWidth; x++)
            {
                var grey = (byte)(30 + 20 * x);
                bitmap.SetPixel(x, y, new SKColor(grey, grey, grey));
            }
        }

        return new PanoramaTexture(SKImage.FromBitmap(bitmap), info);
    }

    /// <summary>
    /// Draws the sphere of <paramref name="info"/> in a 32x32 view, <paramref name="verticalFov"/> tall. At 90° the
    /// focal length is 16.
    /// </summary>
    private static Frame RenderSphere(PanoramaInfo info, double verticalFov = 90)
    {
        var control = new PanoramaControl();
        var window = Show(control, Side, Side);
        var texture = Columns(info);
        control.SetTexture(texture);
        texture.Release();
        // Layout first, so fitting the field of view to the view's shape does not undo the one set here
        window.UpdateLayout();
        control.SetVerticalFieldOfView(verticalFov);
        // The view just turned, which draws it at half size; the pixel tests look at the sharp frame it settles to
        control.SettleNow();
        Assert.False(control.IsMoving);

        var frame = Capture(window);
        Assert.Equal(verticalFov, control.VerticalFovDegrees, 6);

        control.ClearTexture();
        window.Close();
        return frame;
    }

    private static Window Show(PanoramaControl control, int width, int height)
    {
        // The theme's window draws an acrylic backdrop over its background, which a black border covers
        var window = new Window
        {
            Width = width,
            Height = height,
            Background = Brushes.Black,
            Content = new Border { Background = Brushes.Black, Child = control }
        };
        window.Show();
        return window;
    }

    private static Frame Capture(Window window)
    {
        using var rendered = window.CaptureRenderedFrame();
        Assert.NotNull(rendered);
        using var buffer = rendered.Lock();
        var isRgba = buffer.Format == PixelFormat.Rgba8888;
        var pixels = new (byte R, byte G, byte B)[buffer.Size.Width * buffer.Size.Height];
        for (var y = 0; y < buffer.Size.Height; y++)
        {
            for (var x = 0; x < buffer.Size.Width; x++)
            {
                var pixel = (uint)Marshal.ReadInt32(buffer.Address, y * buffer.RowBytes + x * 4);
                // The low byte is red in Rgba8888 and blue in Bgra8888
                pixels[y * buffer.Size.Width + x] = isRgba
                    ? ((byte)pixel, (byte)(pixel >> 8), (byte)(pixel >> 16))
                    : ((byte)(pixel >> 16), (byte)(pixel >> 8), (byte)pixel);
            }
        }

        return new Frame(pixels, buffer.Size.Width);
    }

    private sealed record Frame((byte R, byte G, byte B)[] Pixels, int Width)
    {
        public (byte R, byte G, byte B) At(int x, int y) => Pixels[y * Width + x];
    }

    #endregion
}
