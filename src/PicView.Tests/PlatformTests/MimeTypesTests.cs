#if LINUX
using PicView.Core.Linux.FileAssociations;

namespace PicView.Tests.PlatformTests;

public sealed class MimeTypesTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("PicViewMimeTypes").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    [Theory]
    [InlineData(".jpg", "image/jpeg")]
    [InlineData("JPG", "image/jpeg")]
    [InlineData(".png", "image/png")]
    [InlineData(".tar.gz", "application/x-compressed-tar")]
    [InlineData(".nothing", null)]
    [InlineData("", null)]
    public void For_AnExtension_IsTheTypeWithTheMostWeight(string extension, string? expected)
    {
        // The # is an insertion, as a line that starts with one is read as a directive where LINUX is not defined
        var types = new MimeTypes([Write("system", $"""
            {'#'} This file was automatically generated
            50:image/jpeg:*.jpg
            40:image/apng:*.png
            50:image/png:*.png
            50:application/x-compressed-tar:*.tar.gz
            50:text/x-readme:readme*
            broken
            """)]);

        Assert.Equal(expected, types.For(extension));
    }

    [Fact]
    public void For_TwoFoldersWithTheSameWeight_IsTheFirstFoldersType()
    {
        var types = new MimeTypes([
            Write("user", "50:image/x-mine:*.raw"), Path.Combine(_folder, "missing"),
            Write("system", "50:image/x-panasonic-rw:*.raw")
        ]);

        Assert.Equal("image/x-mine", types.For(".raw"));
    }

    private string Write(string name, string globs)
    {
        var folder = Path.Combine(_folder, name);
        Directory.CreateDirectory(Path.Combine(folder, "mime"));
        File.WriteAllText(Path.Combine(folder, "mime", "globs2"), globs);
        return folder;
    }
}
#endif
