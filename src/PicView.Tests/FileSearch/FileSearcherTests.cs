using PicView.Core.FileSearch;

namespace PicView.Tests.FileSearch;

public sealed class FileSearcherTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(),
        "PicViewTests_FileSearcher_" + Guid.NewGuid().ToString("N"));

    public FileSearcherTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private FileInfo CreateFile(string relativePath)
    {
        var path = Path.Combine(_root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, []);
        return new FileInfo(path);
    }

    [Fact]
    public void GetFileSearchResults_MatchesFolderName_WhenFileNameDoesNotContainInput()
    {
        var file = CreateFile("Holiday/beach.jpg");

        var result = Assert.Single(FileSearcher.GetFileSearchResults([file], "Holiday"));

        Assert.Equal(file.FullName, result.File.FullName);
        Assert.Equal(-1, result.MatchStartIndex);
        Assert.Equal(-1, result.MatchEndIndex);
    }

    [Fact]
    public void GetFileSearchResults_PathFallback_IsCaseInsensitive()
    {
        var file = CreateFile("SummerHoliday/forest.png");

        var result = Assert.Single(FileSearcher.GetFileSearchResults([file], "summerholiday"));

        Assert.Equal(file.FullName, result.File.FullName);
    }

    [Fact]
    public void GetFileSearchResults_OrdersNameMatchesBeforePathOnlyMatches()
    {
        var exact = CreateFile("beach");
        var startsWith = CreateFile("beach_2.jpg");
        var contains = CreateFile("my_beach.jpg");
        var pathOnly = CreateFile("beach_trip/forest.jpg");

        var results = FileSearcher.GetFileSearchResults(
            [pathOnly, contains, startsWith, exact], "beach");

        Assert.Equal(
            [exact.FullName, startsWith.FullName, contains.FullName, pathOnly.FullName],
            results.Select(result => result.File.FullName));
    }

    [Fact]
    public void GetFileSearchResults_ReportsMatchIndexesWithinFileName()
    {
        var file = CreateFile("my_beach.jpg");

        var result = Assert.Single(FileSearcher.GetFileSearchResults([file], "beach"));

        Assert.Equal(3, result.MatchStartIndex);
        Assert.Equal(8, result.MatchEndIndex);
    }

    [Fact]
    public void GetFileSearchResults_OmitsFilesThatMatchNowhere()
    {
        var file = CreateFile("Holiday/beach.jpg");

        Assert.Empty(FileSearcher.GetFileSearchResults([file], "mountain"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void GetFileSearchResults_ReturnsNothingForBlankInput(string input)
    {
        var file = CreateFile("Holiday/beach.jpg");

        Assert.Empty(FileSearcher.GetFileSearchResults([file], input));
    }
}