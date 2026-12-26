using Avalonia;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using PicView.Core.DebugTools;
using PicView.Core.Panorama;
using SkiaSharp;

namespace PicView.Avalonia.Panorama;

/// <summary>
/// Draws the view of the sphere on the render thread, with <see cref="PanoramaShader"/> reading
/// <see cref="PanoramaTexture.Image"/>. It holds its own reference to the texture until it is disposed, so the UI
/// thread can let go of the texture while a frame that shows it is still being drawn.
/// </summary>
/// <param name="bounds">Where the view is drawn, in the control's local DIPs.</param>
/// <param name="texture">The sphere's pixels, which the operation takes a reference to.</param>
/// <param name="camera">Where the view looks.</param>
/// <param name="isMoving">
/// Whether the view is being turned. The software renderer then shades at half size, and stretches the result, to keep up.
/// </param>
internal sealed class PanoramaDrawOperation(Rect bounds, PanoramaTexture texture, PanoramaCamera camera, bool isMoving = false)
    : ICustomDrawOperation
{
    private readonly Rect _bounds = bounds;
    private readonly PanoramaTexture _texture = texture.Acquire();
    private readonly PanoramaCamera _camera = camera;
    private readonly bool _isMoving = isMoving;
    private int _isDisposed;

    public Rect Bounds => _bounds;

    public bool HitTest(Point p) => _bounds.Contains(p);

    public bool Equals(ICustomDrawOperation? other) =>
        other is PanoramaDrawOperation operation &&
        ReferenceEquals(operation._texture, _texture) &&
        operation._camera.Equals(_camera) &&
        operation._isMoving == _isMoving &&
        operation._bounds.Equals(_bounds);

    public void Render(ImmediateDrawingContext context)
    {
        var leaseFeature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
        if (leaseFeature is null)
        {
            return;
        }

        try
        {
            using var skia = leaseFeature.Lease();
            Draw(skia.SkCanvas, skia.GrContext is null && _isMoving);
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(PanoramaDrawOperation), nameof(Render), e);
        }
    }

    private void Draw(SKCanvas canvas, bool halfSize = false)
    {
        var rect = new SKRect((float)_bounds.Left, (float)_bounds.Top, (float)_bounds.Right, (float)_bounds.Bottom);
        using var paint = new SKPaint();
        paint.Color = SKColors.Black;
        canvas.DrawRect(rect, paint);

        if (PanoramaShader.Effect is not { } effect)
        {
            return;
        }

        if (halfSize && ShadeAtHalfSize(canvas, rect, effect))
        {
            return;
        }

        Shade(canvas, rect, effect, paint);
    }

    private void Shade(SKCanvas canvas, SKRect rect, SKRuntimeEffect effect, SKPaint paint)
    {
        var info = _texture.Info;
        var fullWidth = info.FullWidth is 0 ? info.Width : info.FullWidth;
        var fullHeight = info.FullHeight is 0 ? info.Height : info.FullHeight;
        // An image that spans every latitude ends at the poles, where its top and bottom rows are read up to the edge
        // rather than fading into the black around a crop
        var spansAllLatitudes = info.CropTop is 0 && info.Height >= fullHeight;
        using var image = _texture.Image.ToShader(
            info.WrapsHorizontally ? SKShaderTileMode.Repeat : SKShaderTileMode.Decal,
            spansAllLatitudes ? SKShaderTileMode.Clamp : SKShaderTileMode.Decal,
            new SKSamplingOptions(SKFilterMode.Linear));

        var (forward, right, up) = PanoramaGeometry.Basis(_camera);
        var focal = _bounds.Height / 2 / Math.Tan(_camera.VerticalFieldOfView / 2);
        var center = _bounds.Center;
        using var uniforms = new SKRuntimeEffectUniforms(effect);
        uniforms["forward"] = new SKPoint3(forward.X, forward.Y, forward.Z);
        uniforms["right"] = new SKPoint3(right.X, right.Y, right.Z);
        uniforms["up"] = new SKPoint3(up.X, up.Y, up.Z);
        uniforms["focal"] = (float)focal;
        uniforms["center"] = new SKPoint((float)center.X, (float)center.Y);
        uniforms["fullSize"] = new SKPoint(fullWidth, fullHeight);
        uniforms["crop"] = new SKPoint(info.CropLeft, info.CropTop);

        using var children = new SKRuntimeEffectChildren(effect);
        children["image"] = image;

        using var shader = effect.ToShader(uniforms, children);
        paint.Shader = shader;
        canvas.DrawRect(rect, paint);
        paint.Shader = null;
    }

    /// <summary>
    /// Shades the view into a raster surface of half its size in device pixels, then stretches it over the view with
    /// linear sampling. Returns false, drawing nothing, when that surface could not be made.
    /// </summary>
    private bool ShadeAtHalfSize(SKCanvas canvas, SKRect rect, SKRuntimeEffect effect)
    {
        var matrix = canvas.TotalMatrix;
        var scaleX = Math.Abs(matrix.ScaleX) > 0 ? Math.Abs(matrix.ScaleX) : 1;
        var scaleY = Math.Abs(matrix.ScaleY) > 0 ? Math.Abs(matrix.ScaleY) : 1;
        var width = (int)Math.Ceiling(rect.Width * scaleX / 2);
        var height = (int)Math.Ceiling(rect.Height * scaleY / 2);
        if (width < 1 || height < 1)
        {
            return false;
        }

        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        if (surface is null)
        {
            return false;
        }

        var small = surface.Canvas;
        // The shader works in the view's own units, so the small surface is scaled to hold exactly the view
        small.Scale(width / rect.Width, height / rect.Height);
        small.Translate(-rect.Left, -rect.Top);
        using var paint = new SKPaint();
        Shade(small, rect, effect, paint);

        using var snapshot = surface.Snapshot();
        canvas.DrawImage(snapshot, rect, new SKSamplingOptions(SKFilterMode.Linear));
        return true;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _isDisposed, 1) == 0)
        {
            _texture.Release();
        }
    }
}
