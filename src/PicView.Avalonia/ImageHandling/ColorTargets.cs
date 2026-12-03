using PicView.Core.Icc;
using SkiaSharp;

namespace PicView.Avalonia.ImageHandling;

/// <summary>
/// What Skia can do with a <see cref="ColorTransform" />: its target as an <see cref="SKColorSpace" />, and whether a
/// Skia decode can apply the whole transform.
/// </summary>
public static class ColorTargets
{
    /// <summary>The transform <see cref="SkiaTarget" /> last made a color space for, and that color space.</summary>
    private sealed record CachedTarget(ColorTransform Transform, SKColorSpace? Space);

    // Decodes run on pool threads, so the pair is swapped as one. A replaced color space is left to the finalizer,
    // as another decode may still be using it
    private static CachedTarget? _cached;

    /// <summary>
    /// The target of <paramref name="transform" /> as a Skia color space. Null when there is no target (sRGB) or when
    /// Skia can't use the profile, as with lookup-table profiles. The last transform's color space is kept, since every
    /// decode asks for the same one until the transform changes.
    /// </summary>
    internal static SKColorSpace? SkiaTarget(ColorTransform transform)
    {
        if (transform.Target is not { } target)
        {
            return null;
        }

        var cached = Volatile.Read(ref _cached);
        if (cached is not null && ReferenceEquals(cached.Transform, transform))
        {
            return cached.Space;
        }

        var space = CreateIcc(target.Bytes);
        Volatile.Write(ref _cached, new CachedTarget(transform, space));
        return space;
    }

    /// <summary>
    /// Whether Skia can apply <paramref name="transform" /> while decoding: no proof, and a target that is either
    /// sRGB or a profile Skia accepts.
    /// </summary>
    internal static bool CanSkiaDecode(ColorTransform transform) =>
        transform.Proof is null && (transform.Target is null || SkiaTarget(transform) is not null);

    /// <summary>Whether <paramref name="profile" /> is sRGB in effect, so converting to it changes nothing.</summary>
    public static bool IsSrgbEquivalent(IccProfile profile)
    {
        using var space = CreateIcc(profile.Bytes);
        return space?.IsSrgb == true;
    }

    /// <summary>
    /// The color space of an ICC profile, or null when Skia can't use it. <see cref="SKColorSpace.CreateIcc(byte[])" />
    /// throws for a profile it can't parse, rather than returning null.
    /// </summary>
    private static SKColorSpace? CreateIcc(byte[] bytes)
    {
        using var profile = SKColorSpaceIccProfile.Create(bytes);
        return profile is null ? null : SKColorSpace.CreateIcc(profile);
    }
}
