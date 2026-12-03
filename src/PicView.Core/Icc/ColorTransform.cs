namespace PicView.Core.Icc;

/// <summary>
/// The effective color transform a decode applies: the profile the image is converted to (<see cref="Target" />, null
/// for sRGB) and the soft-proof profile it passes through first (<see cref="Proof" />, null when soft-proofing is off).
/// </summary>
/// <remarks>
/// The instance is the identity: a new one is published only when an input changes, so a bitmap decoded under another
/// instance is stale. Compare with <see cref="object.ReferenceEquals" />.
/// </remarks>
public sealed record ColorTransform(IccProfile? Target, IccProfile? Proof)
{
    /// <summary>No conversion beyond today's: sRGB, no proof.</summary>
    public static ColorTransform None { get; } = new(null, null);

    public bool IsNone => Target is null && Proof is null;
}

/// <summary>
/// The color transform decodes apply now, published by <see cref="ColorManagementService" />.
/// </summary>
public static class ColorTransforms
{
    private static ColorTransform _current = ColorTransform.None;

    public static ColorTransform Current
    {
        get => Volatile.Read(ref _current);
        internal set => Volatile.Write(ref _current, value);
    }
}
