#if LINUX
using System.Text;
using PicView.Core.Linux.FileFunctions;

namespace PicView.Tests.Clipboard;

public class CutFileMarksTests
{
    [Theory]
    [InlineData("/tmp/a b#ü%.png", "file:///tmp/a%20b%23%C3%BC%25.png")]
    [InlineData("/tmp/a%20b.png", "file:///tmp/a%2520b.png")]
    [InlineData("/tmp/a?b;c&d.png", "file:///tmp/a%3Fb;c&d.png")]
    public void Gnome_AFile_IsTheWordCutAndItsAddress(string path, string address) =>
        Assert.Equal($"cut\n{address}", Encoding.UTF8.GetString(CutFileMarks.Gnome(path)));

    [Fact]
    public void Kde_IsOne() => Assert.Equal("1"u8, CutFileMarks.Kde());
}
#endif
