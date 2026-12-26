using PicView.Core.Navigation;

namespace PicView.Tests.Navigation;

public sealed class FileTypeResolverTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(),
        "PicViewTests_FileTypeResolver_" + Guid.NewGuid().ToString("N"));

    public FileTypeResolverTests()
    {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private FileInfo CreateFile(string name)
    {
        var path = Path.Combine(_directory, name);
        File.WriteAllBytes(path, []);
        return new FileInfo(path);
    }

    [Fact]
    public void CheckIfLoadableString_PlainPathWithLiteralPercent20_ReturnsTheFile()
    {
        var file = CreateFile("photo%20copy.png");

        var result = FileTypeResolver.CheckIfLoadableString(file.FullName);

        Assert.NotNull(result);
        Assert.Equal(FileTypeResolver.LoadAbleFileType.File, result.Value.Type);
        Assert.Equal(file.FullName, result.Value.Data);
    }

    [Fact]
    public void CheckIfLoadableString_FileUriWithLiteralPercent20_ReturnsTheFile()
    {
        var file = CreateFile("photo%20copy.png");
        var uri = new Uri(file.FullName).AbsoluteUri;

        var result = FileTypeResolver.CheckIfLoadableString(uri);

        Assert.NotNull(result);
        Assert.Equal(FileTypeResolver.LoadAbleFileType.File, result.Value.Type);
        Assert.Equal(file.FullName, result.Value.Data);
    }

    [Fact]
    public void CheckIfLoadableString_FileUriWithEncodedSpace_StillReturnsTheFile()
    {
        var file = CreateFile("photo copy.png");
        var uri = new Uri(file.FullName).AbsoluteUri;

        var result = FileTypeResolver.CheckIfLoadableString(uri);

        Assert.NotNull(result);
        Assert.Equal(FileTypeResolver.LoadAbleFileType.File, result.Value.Type);
        Assert.Equal(file.FullName, result.Value.Data);
    }

    [Fact]
    public void CheckIfLoadableString_PlainDirectoryPathWithLiteralPercent20_ReturnsTheDirectory()
    {
        var directory = Path.Combine(_directory, "holiday%20photos");
        Directory.CreateDirectory(directory);

        var result = FileTypeResolver.CheckIfLoadableString(directory);

        Assert.NotNull(result);
        Assert.Equal(FileTypeResolver.LoadAbleFileType.Directory, result.Value.Type);
        Assert.Equal(directory, result.Value.Data);
    }
}