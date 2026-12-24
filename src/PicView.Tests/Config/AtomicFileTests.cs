using PicView.Core.FileHandling;

namespace PicView.Tests.Config;

public class AtomicFileTests : IDisposable
{
    private const string Old = "{\"old\":\"the whole old file, longer than the new one\"}";
    private const string New = "{\"new\":1}";

    private readonly string _root;
    private readonly string _path;

    public AtomicFileTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"PicView_AtomicFile_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
        _path = Path.Combine(_root, "UserSettings.json");
    }

    public void Dispose()
    {
        try
        {
            foreach (var file in Directory.GetFiles(_root))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(_root, true);
        }
        catch
        {
            // Best effort cleanup
        }
    }

    /// <summary>The names of the files in the test's folder, to show that no temporary file is among them.</summary>
    private string[] FileNames() =>
        [.. Directory.GetFiles(_root).Select(file => Path.GetFileName(file)).Order(StringComparer.Ordinal)];

    private static async Task WriteHalfThenFail(Stream stream)
    {
        await stream.WriteAsync("{\"new\":"u8.ToArray()).ConfigureAwait(false);
        await stream.FlushAsync().ConfigureAwait(false);
        throw new IOException("There is not enough space on the disk");
    }

    [Fact]
    public async Task WriteAllTextAsync_ExistingFile_ReplacesItsContents()
    {
        File.WriteAllText(_path, Old);

        await AtomicFile.WriteAllTextAsync(_path, New);

        Assert.Equal(New, File.ReadAllText(_path));
        Assert.Equal(["UserSettings.json"], FileNames());
    }

    [Fact]
    public async Task WriteAllTextAsync_TextOutsideAscii_IsUtf8WithoutAByteOrderMark()
    {
        await AtomicFile.WriteAllTextAsync(_path, "æ");

        Assert.Equal([0xC3, 0xA6], File.ReadAllBytes(_path));
    }

    [Fact]
    public async Task WriteAsync_FailsHalfway_KeepsTheOldFileWhole()
    {
        File.WriteAllText(_path, Old);

        await Assert.ThrowsAsync<IOException>(() => AtomicFile.WriteAsync(_path, WriteHalfThenFail));

        Assert.Equal(Old, File.ReadAllText(_path));
        Assert.Equal(["UserSettings.json"], FileNames());
    }

    [Fact]
    public async Task WriteAsync_FailsHalfwayWithNoOldFile_LeavesNoFile()
    {
        await Assert.ThrowsAsync<IOException>(() => AtomicFile.WriteAsync(_path, WriteHalfThenFail));

        Assert.Empty(FileNames());
    }

    [Fact]
    public async Task WriteAllTextAsync_TemporaryFileLeftByACrash_IsReplaced()
    {
        // The leftover of a hidden file is hidden too, and Windows refuses to write over a hidden file
        var leftover = AtomicFile.TempPathFor(_path);
        File.WriteAllText(leftover, "{\"cut off\":");
        File.SetAttributes(leftover, FileAttributes.Hidden);
        File.WriteAllText(_path, Old);

        await AtomicFile.WriteAllTextAsync(_path, New);

        Assert.Equal(New, File.ReadAllText(_path));
        Assert.Equal(["UserSettings.json"], FileNames());
    }

    [Fact]
    public async Task WriteAllTextAsync_ReadOnlyFile_ThrowsAndKeepsIt()
    {
        File.WriteAllText(_path, Old);
        File.SetAttributes(_path, FileAttributes.ReadOnly);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => AtomicFile.WriteAllTextAsync(_path, New));

        Assert.Equal(Old, File.ReadAllText(_path));
        Assert.True(File.GetAttributes(_path).HasFlag(FileAttributes.ReadOnly));
        Assert.Equal(["UserSettings.json"], FileNames());
    }

    [Fact]
    public async Task WriteAllTextAsync_HiddenFile_IsReplacedAndStaysHidden()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows keeps hidden as an attribute of the file");
        File.WriteAllText(_path, Old);
        File.SetAttributes(_path, FileAttributes.Hidden);

        await AtomicFile.WriteAllTextAsync(_path, New);

        Assert.Equal(New, File.ReadAllText(_path));
        Assert.True(File.GetAttributes(_path).HasFlag(FileAttributes.Hidden));
    }

    [Fact]
    public async Task WriteAllTextAsync_FileOnlyItsOwnerMayRead_StaysThatWay()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows has no file modes");
            return;
        }

        File.WriteAllText(_path, Old);
        File.SetUnixFileMode(_path, UnixFileMode.UserRead | UnixFileMode.UserWrite);

        await AtomicFile.WriteAllTextAsync(_path, New);

        Assert.Equal(New, File.ReadAllText(_path));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(_path));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WriteAllTextAsync_SymbolicLink_WritesTheFileItPointsTo(bool targetExists)
    {
        var elsewhere = Path.Combine(_root, "dotfiles");
        Directory.CreateDirectory(elsewhere);
        var real = Path.Combine(elsewhere, "picview.json");
        if (targetExists)
        {
            File.WriteAllText(real, Old);
        }

        var linkTarget = Path.Combine("dotfiles", "picview.json");
        try
        {
            File.CreateSymbolicLink(_path, linkTarget);
        }
        catch (IOException) when (OperatingSystem.IsWindows())
        {
            Assert.Skip("Making a symbolic link on Windows needs developer mode or an administrator");
        }

        await AtomicFile.WriteAllTextAsync(_path, New);

        Assert.Equal(linkTarget, new FileInfo(_path).LinkTarget);
        Assert.Equal(New, File.ReadAllText(real));
        Assert.Equal(["UserSettings.json"], FileNames());
        Assert.Equal([real], Directory.GetFiles(elsewhere));
    }

    [Fact]
    public async Task WriteAllTextAsync_FileBrieflyOpenElsewhere_WaitsForIt()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses to replace a file that is open elsewhere");
        File.WriteAllText(_path, Old);

        Task writing;
        await using (new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            writing = AtomicFile.WriteAllTextAsync(_path, New);
            await Task.WhenAny(writing, Task.Delay(50, TestContext.Current.CancellationToken));
        }

        await writing;
        Assert.Equal(New, File.ReadAllText(_path));
        Assert.Equal(["UserSettings.json"], FileNames());
    }
}
