namespace PicView.Tests.FileTests;

/// <summary>
/// Another spelling of the same path, for tests of a file met again: in capitals where the system ignores letter case,
/// and as it is on Linux, where capitals would make it another file.
/// </summary>
internal static class OtherCase
{
    public static string Of(string path) => OperatingSystem.IsLinux() ? path : path.ToUpperInvariant();
}
