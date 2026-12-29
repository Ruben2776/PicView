using PicView.Core.FileHandling;

namespace PicView.Tests.FileTests;

public sealed class FilePathsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("PicViewFilePaths").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void Comparison_LetterCaseCountsOnlyOnLinux()
    {
        var countsHere = OperatingSystem.IsLinux();

        Assert.Equal(countsHere ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase, FilePaths.Comparison);
        Assert.Equal(!countsHere, FilePaths.AreSame("/pics/IMG.jpg", "/pics/img.jpg"));
        Assert.Equal(!countsHere, FilePaths.Comparer.Equals("/pics/IMG.jpg", "/pics/img.jpg"));
        Assert.True(FilePaths.AreSame("/pics/img.jpg", "/pics/img.jpg"));
        Assert.False(FilePaths.AreSame("/pics/img.jpg", "/pics/img.png"));
    }

    [Fact]
    public void AreOneFile_TwoFilesOnTheDisk_AreNot()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux can hold both in one folder");
        var upper = Write("IMG.jpg");
        var lower = Write("img.jpg");

        Assert.False(FilePaths.AreOneFile(upper, lower));
        Assert.True(FilePaths.AreOneFile(upper, upper));
    }

    [Fact]
    public void AreOneFile_NoFileUnderTheOtherName_AreNot()
    {
        var file = Write("img.jpg");

        Assert.Equal(!OperatingSystem.IsLinux(), FilePaths.AreOneFile(file, Path.Combine(_folder, "IMG.jpg")));
        Assert.False(FilePaths.AreOneFile(file, Path.Combine(_folder, "other.jpg")));
    }

    // As on a memory card or Windows drive in use on Linux: both names open the file, which the folder lists once
    [Theory]
    [InlineData(new[] { "img.jpg" }, true)]
    [InlineData(new[] { "IMG.jpg", "other.jpg" }, true)]
    [InlineData(new[] { "IMG.jpg", "img.jpg" }, false)]
    public void AreOneFile_BothNamesOpenAFile_TheFolderTells(string[] listed, bool expected) =>
        Assert.Equal(expected, FilePaths.AreOneFile("/pics/IMG.jpg", "/pics/img.jpg", _ => true,
            folder => folder is "/pics" or "\\pics" ? listed : ["pics"]));

    [Theory]
    [InlineData(new[] { "Pics" }, true)]
    [InlineData(new[] { "Pics", "pics" }, false)]
    public void AreOneFile_FoldersDifferInCase_TheirFolderTells(string[] listed, bool expected) =>
        Assert.Equal(expected, FilePaths.AreOneFile("/Pics/img.jpg", "/pics/img.jpg", _ => true,
            folder => folder is "/" or "\\" ? listed : ["img.jpg"]));

    [Fact]
    public void AreOneFile_AFolderThatCannotBeListed_AreTakenAsOne() =>
        Assert.True(FilePaths.AreOneFile("/pics/IMG.jpg", "/pics/img.jpg", _ => true,
            _ => throw new UnauthorizedAccessException()));

    private string Write(string name)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllText(path, name);
        return path;
    }
}
