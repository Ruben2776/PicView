#if LINUX
using PicView.Core.Linux.FileAssociations;

namespace PicView.Tests.PlatformTests;

public class MimeAppsListTests
{
    private const string Id = "picview.desktop";

    [Theory]
    [InlineData("image/png=picview.desktop;org.gnome.Loupe.desktop;", "image/png=org.gnome.Loupe.desktop;")]
    [InlineData("image/png=org.gnome.Loupe.desktop;picview.desktop", "image/png=org.gnome.Loupe.desktop")]
    [InlineData("image/png = picview.desktop;org.gnome.Loupe.desktop", "image/png = org.gnome.Loupe.desktop")]
    public void WithoutDefault_AmongOthers_RemovesOnlyPicView(string line, string expected) =>
        Assert.Equal($"[Default Applications]\n{expected}\nimage/gif=picview.desktop\n",
            MimeAppsList.WithoutDefault($"[Default Applications]\n{line}\nimage/gif=picview.desktop\n", "image/png", Id));

    [Theory]
    [InlineData("image/png=picview.desktop\n")]
    [InlineData("image/png=picview.desktop;\n")]
    public void WithoutDefault_AsTheOnlyApp_DropsTheLine(string line) =>
        Assert.Equal("# mine\n[Default Applications]\nimage/gif=org.gnome.Loupe.desktop\n",
            MimeAppsList.WithoutDefault($"# mine\n[Default Applications]\n{line}image/gif=org.gnome.Loupe.desktop\n",
                "image/png", Id));

    [Fact]
    public void WithoutDefault_InAnotherSection_LeavesIt()
    {
        const string other = "[Added Associations]\nimage/png=picview.desktop;\n\n[Removed Associations]\nimage/png=picview.desktop;\n";

        Assert.Equal(other + "[Default Applications]\n",
            MimeAppsList.WithoutDefault(other + "[Default Applications]\nimage/png=picview.desktop\n", "image/png", Id));
    }

    [Theory]
    [InlineData("")]
    [InlineData("[Default Applications]")]
    [InlineData("[Default Applications]\r\nimage/png=org.gnome.Loupe.desktop;\r\n\r\n# image/png=picview.desktop")]
    [InlineData("[Default Applications]\nimage/png=mypicview.desktop\nimage/pngx=picview.desktop\n\n\n")]
    public void WithoutDefault_NothingOfPicView_ReturnsTheSameText(string text) =>
        Assert.Equal(text, MimeAppsList.WithoutDefault(text, "image/png", Id));

    [Theory]
    [InlineData("[Default Applications]\nimage/png=picview.desktop;org.gnome.Loupe.desktop;", "picview.desktop")]
    [InlineData("[Default Applications]\r\nimage/png = org.gnome.Loupe.desktop\r\n", "org.gnome.Loupe.desktop")]
    [InlineData("[Default Applications]\nimage/png=a.desktop\nimage/png=b.desktop\n", "b.desktop")]
    [InlineData("[Default Applications]\nimage/png=;\n", null)]
    [InlineData("[Default Applications]\n#image/png=picview.desktop\nimage/gif=picview.desktop\n", null)]
    [InlineData("[Added Associations]\nimage/png=picview.desktop;\n", null)]
    [InlineData("", null)]
    public void DefaultFor_IsTheFirstAppNamedAsTheDefault(string text, string? expected) =>
        Assert.Equal(expected, MimeAppsList.DefaultFor(text, "image/png"));
}
#endif
