#if LINUX
using PicView.Core.Linux.FileFunctions;

namespace PicView.Tests.FileTests;

public class LinuxFileHelperTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"PicView.LinuxFileHelperTests.{Guid.NewGuid():N}");
    private readonly string _dataHome = Path.Combine(Path.GetTempPath(), $"PicView.LinuxDataHome.{Guid.NewGuid():N}");
    private readonly string? _originalDataHome;

    public LinuxFileHelperTests()
    {
        Directory.CreateDirectory(_directory);
        Directory.CreateDirectory(_dataHome);
        _originalDataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        Environment.SetEnvironmentVariable("XDG_DATA_HOME", _dataHome);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("XDG_DATA_HOME", _originalDataHome);
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }

        if (Directory.Exists(_dataHome))
        {
            Directory.Delete(_dataHome, recursive: true);
        }
    }

    [Fact]
    public void DeleteFile_Permanently_DeletesFileAndReturnsTrue()
    {
        var path = Path.Combine(_directory, "image.jpg");
        File.WriteAllBytes(path, [1, 2, 3]);

        Assert.True(LinuxFileHelper.DeleteFile(path, recycle: false));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void DeleteFile_Permanently_DeletesDirectoryRecursively()
    {
        var path = Path.Combine(_directory, "folder");
        Directory.CreateDirectory(path);
        File.WriteAllBytes(Path.Combine(path, "nested.jpg"), [1, 2, 3]);

        Assert.True(LinuxFileHelper.DeleteFile(path, recycle: false));
        Assert.False(Directory.Exists(path));
    }

    [Fact]
    public void DeleteFile_Permanently_MissingPath_ReturnsFalse()
    {
        Assert.False(LinuxFileHelper.DeleteFile(Path.Combine(_directory, "missing.jpg"), recycle: false));
    }

    [Fact]
    public void DeleteFile_Recycle_MovesFileToTrashWithInfoEntry()
    {
        var path = Path.Combine(_directory, "my photo.jpg");
        File.WriteAllBytes(path, [1, 2, 3]);

        Assert.True(LinuxFileHelper.DeleteFile(path, recycle: true));
        Assert.False(File.Exists(path));

        var trash = Path.Combine(_dataHome, "Trash");
        var trashedFile = Path.Combine(trash, "files", "my photo.jpg");
        var infoFile = Path.Combine(trash, "info", "my photo.jpg.trashinfo");
        Assert.True(File.Exists(trashedFile));
        Assert.True(File.Exists(infoFile));

        var lines = File.ReadAllLines(infoFile);
        Assert.Equal("[Trash Info]", lines[0]);
        Assert.StartsWith("Path=", lines[1], StringComparison.Ordinal);
        Assert.DoesNotContain(' ', lines[1]); // spaces are percent-encoded in the Path key
        Assert.Contains("%20", lines[1], StringComparison.Ordinal);
        Assert.EndsWith("/my%20photo.jpg", lines[1], StringComparison.Ordinal);
        Assert.StartsWith("DeletionDate=", lines[2], StringComparison.Ordinal);
        Assert.True(DateTime.TryParseExact(lines[2]["DeletionDate=".Length..], "yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out _));
    }

    [Fact]
    public void MoveFileToRecycleBin_NameCollision_ChoosesUniqueName()
    {
        var first = Path.Combine(_directory, "one", "image.png");
        var second = Path.Combine(_directory, "two", "image.png");
        Directory.CreateDirectory(Path.GetDirectoryName(first)!);
        Directory.CreateDirectory(Path.GetDirectoryName(second)!);
        File.WriteAllBytes(first, [1]);
        File.WriteAllBytes(second, [2]);

        Assert.True(LinuxFileHelper.MoveFileToRecycleBinAsync(first));
        Assert.True(LinuxFileHelper.MoveFileToRecycleBinAsync(second));

        var files = Path.Combine(_dataHome, "Trash", "files");
        var infos = Path.Combine(_dataHome, "Trash", "info");
        Assert.True(File.Exists(Path.Combine(files, "image.png")));
        Assert.True(File.Exists(Path.Combine(files, "image.2.png")));
        Assert.True(File.Exists(Path.Combine(infos, "image.png.trashinfo")));
        Assert.True(File.Exists(Path.Combine(infos, "image.2.png.trashinfo")));
    }

    [Fact]
    public void MoveFileToRecycleBin_Directory_MovesDirectory()
    {
        var path = Path.Combine(_directory, "folder");
        Directory.CreateDirectory(path);
        File.WriteAllBytes(Path.Combine(path, "nested.jpg"), [1, 2, 3]);

        Assert.True(LinuxFileHelper.MoveFileToRecycleBinAsync(path));
        Assert.False(Directory.Exists(path));
        Assert.True(File.Exists(Path.Combine(_dataHome, "Trash", "files", "folder", "nested.jpg")));
    }

    [Fact]
    public void MoveFileToRecycleBin_MissingPath_ReturnsFalse()
    {
        Assert.False(LinuxFileHelper.MoveFileToRecycleBinAsync(Path.Combine(_directory, "missing.jpg")));
    }

    [Fact]
    public void CanMoveToRecycleBin_ExistingFile_ReturnsTrue_MissingFile_ReturnsFalse()
    {
        var existing = Path.Combine(_directory, "image.jpg");
        File.WriteAllBytes(existing, [1]);

        Assert.True(LinuxFileHelper.CanMoveToRecycleBin(existing));
        Assert.False(LinuxFileHelper.CanMoveToRecycleBin(Path.Combine(_directory, "missing.jpg")));
    }

    [Fact]
    public void GetTrashDirectory_UsesXdgDataHome()
    {
        Assert.Equal(Path.Combine(_dataHome, "Trash"), LinuxFileHelper.GetTrashDirectory());
    }

    [Fact]
    public void BuildTrashInfo_PercentEncodesNonAsciiAndReservedCharacters()
    {
        var info = LinuxFileHelper.BuildTrashInfo("/home/user/图片 100%.jpg", new DateTime(2026, 1, 2, 3, 4, 5));

        var lines = info.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("[Trash Info]", lines[0]);
        Assert.Equal("Path=/home/user/%E5%9B%BE%E7%89%87%20100%25.jpg", lines[1]);
        Assert.Equal("DeletionDate=2026-01-02T03:04:05", lines[2]);
    }

    [Theory]
    [InlineData("/home/user/image.png", "file:///home/user/image.png")]
    [InlineData("/home/user/my image.png", "file:///home/user/my%20image.png")]
    public void GetFileUrl_ReturnsFileUri(string path, string expected)
    {
        Assert.Equal(expected, LinuxFileHelper.GetFileUrl(path));
    }

    [Fact]
    public void GetFileUrl_Empty_ReturnsNull()
    {
        Assert.Null(LinuxFileHelper.GetFileUrl(string.Empty));
        Assert.Null(LinuxFileHelper.GetFileUrl(null));
    }
}
#endif