using PicView.Core.Extensions;

namespace PicView.Tests.Extensions;

public sealed class FileExtensionsTests
{
    [Fact]
    public void GetReadableFileSize_Largest64BitSize_FormatsTwoDecimalDigits()
    {
        Assert.Equal("7.99 EB", long.MaxValue.GetReadableFileSize());
    }

    [Fact]
    public void TryFormatReadableFileSize_Largest64BitSize_FormatsTwoDecimalDigits()
    {
        Span<char> buffer = stackalloc char[FileExtensions.MaxReadableFileSizeLength];

        Assert.True(long.MaxValue.TryFormatReadableFileSize(buffer, out var written));
        Assert.Equal("7.99 EB", new string(buffer[..written]));
    }
}