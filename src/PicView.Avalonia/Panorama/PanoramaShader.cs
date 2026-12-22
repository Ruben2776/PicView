using PicView.Core.DebugTools;
using SkiaSharp;

namespace PicView.Avalonia.Panorama;

/// <summary>
/// The SkSL shader that draws the sphere: for each pixel of the view, the ray through it is turned into a longitude
/// and a latitude, and the texture is read where the equirectangular image lays that point out.
/// </summary>
internal static class PanoramaShader
{
    /// <summary>
    /// The shader's source. Its coordinates are the control's local DIPs. <c>image</c> is the texture; the camera's
    /// basis, the focal length and the view's center place the ray; <c>fullSize</c> and <c>crop</c> place the texture
    /// in the full sphere.
    /// </summary>
    public const string Source = """
        uniform shader image;
        uniform float3 forward; uniform float3 right; uniform float3 up;
        uniform float focal; uniform float2 center; uniform float2 fullSize; uniform float2 crop;
        half4 main(float2 p) {
            float2 s = (p - center) / focal;
            float3 dir = forward + up * (-s.y) + right * s.x;
            float lat = asin(clamp(dir.y / length(dir), -1.0, 1.0));
            float lon = atan(dir.x, dir.z);
            float2 sphere = float2((lon / 6.28318531 + 0.5) * fullSize.x, (0.5 - lat / 3.14159265) * fullSize.y);
            return image.eval(sphere - crop);
        }
        """;

    private static readonly Lazy<SKRuntimeEffect?> LazyEffect =
        new(() => Compile(Source), LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The compiled <see cref="Source"/>, or null when Skia could not compile it.</summary>
    public static SKRuntimeEffect? Effect => LazyEffect.Value;

    /// <summary>Compiles <paramref name="source"/> as a shader, or returns null, logging why, when it does not compile.</summary>
    internal static SKRuntimeEffect? Compile(string source)
    {
        try
        {
            var effect = SKRuntimeEffect.CreateShader(source, out var errors);
            if (effect is not null && string.IsNullOrEmpty(errors))
            {
                return effect;
            }

            effect?.Dispose();
            DebugHelper.LogDebug(nameof(PanoramaShader), nameof(Compile), errors ?? "The shader did not compile.");
            return null;
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(PanoramaShader), nameof(Compile), e);
            return null;
        }
    }
}
