using PicView.Core.FileHandling;

namespace PicView.Tests.FileTests;

public sealed class DuplicateFileTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("PicViewDuplicateTests_").FullName;

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task Duplicate_SkipsDirectoryNamedLikeTheNextCandidate()
    {
        var source = Path.Combine(_directory, "photo.png");
        await File.WriteAllBytesAsync(source, [1, 2, 3], TestContext.Current.CancellationToken);
        var blocked = Path.Combine(_directory, "photo(1).png");
        Directory.CreateDirectory(blocked);

        var result = await FileHelper.DuplicateAndReturnFileNameAsync(source);

        var expected = Path.Combine(_directory, "photo(2).png");
        Assert.Equal(expected, result);
        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(expected, TestContext.Current.CancellationToken));
        Assert.True(Directory.Exists(blocked));
    }

    [Fact]
    public async Task Duplicate_SkipsBothFilesAndDirectoriesInSequence()
    {
        var source = Path.Combine(_directory, "photo.png");
        await File.WriteAllBytesAsync(source, [4, 5, 6], TestContext.Current.CancellationToken);
        var existingFile = Path.Combine(_directory, "photo(1).png");
        await File.WriteAllBytesAsync(existingFile, [9], TestContext.Current.CancellationToken);
        var blocked = Path.Combine(_directory, "photo(2).png");
        Directory.CreateDirectory(blocked);

        var result = await FileHelper.DuplicateAndReturnFileNameAsync(source);

        var expected = Path.Combine(_directory, "photo(3).png");
        Assert.Equal(expected, result);
        Assert.Equal([4, 5, 6], await File.ReadAllBytesAsync(expected, TestContext.Current.CancellationToken));
        Assert.Equal([9], await File.ReadAllBytesAsync(existingFile, TestContext.Current.CancellationToken));
        Assert.True(Directory.Exists(blocked));
    }

    [Fact]
    public async Task Duplicate_CopiesBytesNextToTheOriginalWhenNoNameIsTaken()
    {
        var source = Path.Combine(_directory, "photo(1).png");
        await File.WriteAllBytesAsync(source, [7, 8], TestContext.Current.CancellationToken);

        var result = await FileHelper.DuplicateAndReturnFileNameAsync(source);

        var expected = Path.Combine(_directory, "photo(2).png");
        Assert.Equal(expected, result);
        Assert.Equal([7, 8], await File.ReadAllBytesAsync(expected, TestContext.Current.CancellationToken));
    }
}