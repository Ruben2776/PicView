#if LINUX
using PicView.Core.FileHandling;
using PicView.Core.Linux;
using PicView.Core.Linux.FileHandling;

namespace PicView.Tests.PlatformTests;

public class LinuxArchiveExtractionTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"PicView.LinuxArchive.{Guid.NewGuid():N}");

    public LinuxArchiveExtractionTests()
    {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (Exception)
        {
            // Leftover temp files should not fail the test run.
        }
    }

    [Fact]
    public void BuildArguments_ExtractsEverySupportedImageExtensionCaseInsensitively()
    {
        var archivePath = Path.Combine(_directory, "book.cb7");
        var outputDirectory = Path.Combine(_directory, "out");

        var arguments = ArchiveExtractionHelper.BuildArguments(archivePath, outputDirectory);

        Assert.Equal("x", arguments[0]);
        Assert.Equal(archivePath, arguments[1]);
        Assert.Contains($"-o{outputDirectory}", arguments);
        Assert.Contains("-r", arguments);
        Assert.Contains("-aou", arguments);
        Assert.Contains("-ssc-", arguments);
        foreach (var extension in SupportedFiles.FileExtensions)
        {
            Assert.Contains($"*{extension}", arguments);
        }
    }

    [Fact]
    public void FindExtractor_SkipsNonExecutableFilesAndPrefersSevenZip()
    {
        var directory = Path.Combine(_directory, "bin");
        Directory.CreateDirectory(directory);

        // A non-executable 7zz must not hide an executable 7z.
        var nonExecutable = Path.Combine(directory, "7zz");
        File.WriteAllText(nonExecutable, string.Empty);
        File.SetUnixFileMode(nonExecutable, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        var sevenZip = Path.Combine(directory, "7z");
        File.WriteAllText(sevenZip, string.Empty);
        File.SetUnixFileMode(sevenZip, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        Assert.Equal(sevenZip, ArchiveExtractionHelper.FindExtractor(directory));

        File.SetUnixFileMode(nonExecutable,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        Assert.Equal(nonExecutable, ArchiveExtractionHelper.FindExtractor(directory));
    }

    [Fact]
    public void FindExtractor_ReturnsNullWhenPathIsEmptyOrHasNoExtractor()
    {
        var directory = Path.Combine(_directory, "empty");
        Directory.CreateDirectory(directory);

        Assert.Null(ArchiveExtractionHelper.FindExtractor(string.Empty));
        Assert.Null(ArchiveExtractionHelper.FindExtractor(directory));
        Assert.Null(ArchiveExtractionHelper.FindExtractor(
            string.Join(Path.PathSeparator, _directory, Path.GetTempPath() + "does-not-exist")));
    }

    [Fact]
    public async Task ExtractWithLocalSoftwareAsync_ReturnsFalseForMissingArchive()
    {
        var archivePath = Path.Combine(_directory, "missing.7z");
        var outputDirectory = Path.Combine(_directory, "out");
        Directory.CreateDirectory(outputDirectory);

        Assert.False(await ArchiveExtractionHelper.ExtractWithLocalSoftwareAsync(archivePath, outputDirectory));
    }

    [Fact]
    public async Task ExtractWithLocalSoftwareAsync_ExtractsSupportedImagesFromNestedFolders()
    {
        var extractor = ArchiveExtractionHelper.FindExtractor();
        Assert.SkipWhen(extractor is null, "No 7-Zip compatible extractor (7zz, 7z or 7za) is installed");

        var source = Path.Combine(_directory, "src");
        Directory.CreateDirectory(Path.Combine(source, "sub"));
        File.WriteAllText(Path.Combine(source, "a.jpg"), "a");
        File.WriteAllText(Path.Combine(source, "UP.JPG"), "b");
        File.WriteAllText(Path.Combine(source, "note.txt"), "c");
        File.WriteAllText(Path.Combine(source, "sub", "p.png"), "d");

        var archivePath = Path.Combine(_directory, "my archive.cb7");
        var created = LinuxProcess.RunCapture(extractor!, ["a", "-bd", archivePath, source], 30_000,
            out _, out var createError);
        Assert.True(created, createError);

        var outputDirectory = Path.Combine(_directory, "out dir");
        Directory.CreateDirectory(outputDirectory);

        var extracted = await ArchiveExtractionHelper.ExtractWithLocalSoftwareAsync(archivePath, outputDirectory);

        Assert.True(extracted);
        var files = Directory.GetFiles(outputDirectory, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(outputDirectory, file).Replace('\\', '/'))
            .OrderBy(file => file, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(["src/UP.JPG", "src/a.jpg", "src/sub/p.png"], files);
    }

    [Fact]
    public async Task ExtractWithLocalSoftwareAsync_ReturnsFalseForCorruptArchive()
    {
        var extractor = ArchiveExtractionHelper.FindExtractor();
        Assert.SkipWhen(extractor is null, "No 7-Zip compatible extractor (7zz, 7z or 7za) is installed");

        var archivePath = Path.Combine(_directory, "broken.7z");
        await File.WriteAllTextAsync(archivePath, "this is not a 7z archive");
        var outputDirectory = Path.Combine(_directory, "out");
        Directory.CreateDirectory(outputDirectory);

        Assert.False(await ArchiveExtractionHelper.ExtractWithLocalSoftwareAsync(archivePath, outputDirectory));
    }
}
#endif