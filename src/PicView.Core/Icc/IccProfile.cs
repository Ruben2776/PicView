namespace PicView.Core.Icc;

/// <summary>
/// The data color space of an ICC profile, read from its header.
/// </summary>
public enum IccDataColorSpace
{
    Rgb,
    Cmyk,
    Gray,
    Other
}

/// <summary>
/// Why a file was not accepted as an ICC profile.
/// </summary>
public enum IccRejection
{
    None,
    Missing,
    NotIcc,
    Truncated
}

/// <summary>
/// A validated ICC profile: its raw bytes, data color space and a display description.
/// </summary>
public sealed record IccProfile(byte[] Bytes, IccDataColorSpace ColorSpace, string Description);

/// <summary>
/// The outcome of reading an ICC profile file. <see cref="Profile" /> is null when <see cref="Rejection" /> is not
/// <see cref="IccRejection.None" />.
/// </summary>
public readonly record struct IccReadResult(IccProfile? Profile, IccRejection Rejection);
