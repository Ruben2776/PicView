using System.Globalization;
using PicView.Core.Extensions;
using PicView.Core.Localization;
using PicView.Core.Titles;

namespace PicView.Tests.Titles;

/// <summary>
/// The exact text of the titles built on every navigation, so a change to how they are built cannot change a character.
/// </summary>
[Collection("Sequential")]
public sealed class ImageTitleFormatterTests : IDisposable
{
    private readonly string _directory;

    public ImageTitleFormatterTests()
    {
        SetDefaults();
        TranslationManager.LoadLanguage("en");
        _directory = Path.Combine(Path.GetTempPath(), "PicViewImageTitleFormatterTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }

    private static string File => TranslationManager.Translation.File!;
    private static string Files => TranslationManager.Translation.Files!;
    private static string DecimalSeparator => CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;

    private FileInfo CreateFile(string name, long length)
    {
        var path = Path.Combine(_directory, name);
        using (var stream = System.IO.File.Create(path))
        {
            stream.SetLength(length);
        }

        return new FileInfo(path);
    }

    [Fact]
    public void GenerateTitleStrings_File_GivesAllThreeTitles()
    {
        var file = CreateFile("photo.jpg", 1536);

        var titles = ImageTitleFormatter.GenerateTitleStrings(new ImageTitleInfo(file, 1920, 1080, 2, 10), 100);

        var tail = $" 3/10 {Files} (1920 x 1080, 16:9) 1{DecimalSeparator}5 KB";
        Assert.Equal("photo.jpg" + tail, titles.BaseTitle);
        Assert.Equal("photo.jpg" + tail + " - PicView", titles.TitleWithAppName);
        Assert.Equal(file.FullName + tail, titles.FilePathTitle);
    }

    [Theory]
    [InlineData(0, "")]
    [InlineData(100, "")]
    [InlineData(150, ", 150%")]
    [InlineData(7, ", 7%")]
    public void GenerateTitleStrings_Zoom_IsShownUnlessNoneOrNormal(int zoom, string zoomText)
    {
        var file = CreateFile("photo.jpg", 900);

        var titles = ImageTitleFormatter.GenerateTitleStrings(new ImageTitleInfo(file, 800, 600, 0, 1), zoom);

        var tail = $" 1/1 {File} (800 x 600, 4:3) 900 B{zoomText}";
        Assert.Equal("photo.jpg" + tail, titles.BaseTitle);
        Assert.Equal("photo.jpg" + tail + " - PicView", titles.TitleWithAppName);
        Assert.Equal(file.FullName + tail, titles.FilePathTitle);
    }

    [Fact]
    public void Titles_RightToLeftLanguage_KeepTheSizeInOrder()
    {
        TranslationManager.LoadLanguage("he");
        try
        {
            var info = new ImageTitleInfo(CreateFile("photo.jpg", 1536), 1920, 1080, 2, 10);
            var titles = ImageTitleFormatter.GenerateTitleStrings(info, 100);
            var sideBySide = ImageTitleFormatter.GenerateTitleForSideBySide(info, info, 100, [info.FileInfo]);
            var single = ImageTitleFormatter.GenerateTitleForSingleImage(1920, 1080, "תמונה", 100);

            // After a Hebrew word the width takes its direction, unless a left-to-right mark comes before it
            const string size = "(\u200E1920 x 1080, 16:9)";
            Assert.All([titles.BaseTitle, titles.TitleWithAppName, titles.FilePathTitle, single.BaseTitle],
                static title => Assert.Contains(size, title, StringComparison.Ordinal));
            Assert.Equal(3, sideBySide.BaseTitle.Split(size).Length);
        }
        finally
        {
            TranslationManager.LoadLanguage("en");
        }
    }

    [Fact]
    public void Titles_RightToLeftLanguage_KeepNamesAndPathsInOrder()
    {
        TranslationManager.LoadLanguage("he");
        try
        {
            // Without the marks around it, which are invisible, the name would read "jpg.001"
            const string name = "\u2066001.jpg\u2069";
            const string secondName = "\u2066002.jpg\u2069";
            var info = new ImageTitleInfo(CreateFile("001.jpg", 1536), 1920, 1080, 2, 10);
            var second = new ImageTitleInfo(CreateFile("002.jpg", 1536), 1920, 1080, 3, 10);
            var path = $"\u2066{info.FileInfo.FullName}\u2069";
            var titles = ImageTitleFormatter.GenerateTitleStrings(info, 100);
            var tiff = ImageTitleFormatter.GenerateTiffTitleStrings(info, 100, 1, 5);
            var sideBySide = ImageTitleFormatter.GenerateTitleForSideBySide(info, second, 100, [info.FileInfo]);
            var single = ImageTitleFormatter.GenerateTitleForSingleImage(1920, 1080, "001.jpg", 100);

            Assert.StartsWith(name + " ", titles.BaseTitle, StringComparison.Ordinal);
            Assert.StartsWith(name + " ", titles.TitleWithAppName, StringComparison.Ordinal);
            Assert.StartsWith(path + " ", titles.FilePathTitle, StringComparison.Ordinal);
            Assert.StartsWith("\u2066001.jpg [2/5]\u2069 ", tiff.BaseTitle, StringComparison.Ordinal);
            Assert.StartsWith($"\u2066{info.FileInfo.FullName} [2/5]\u2069 ", tiff.FilePathTitle, StringComparison.Ordinal);
            Assert.StartsWith(name + " ", single.BaseTitle, StringComparison.Ordinal);
            Assert.StartsWith(name + " ", sideBySide.BaseTitle, StringComparison.Ordinal);
            Assert.Contains($" {secondName} ", sideBySide.BaseTitle, StringComparison.Ordinal);
            Assert.StartsWith(path + " ", sideBySide.FilePathTitle, StringComparison.Ordinal);
            Assert.Contains($" \u2066{second.FileInfo.FullName}\u2069 ", sideBySide.FilePathTitle, StringComparison.Ordinal);
        }
        finally
        {
            TranslationManager.LoadLanguage("en");
        }
    }

    [Fact]
    public void GenerateTitleStrings_AspectRatioOutsideLimits_IsLeftOut()
    {
        var file = CreateFile("wide.png", 3 * 1024 * 1024);

        var titles = ImageTitleFormatter.GenerateTitleStrings(new ImageTitleInfo(file, 1921, 1080, 0, 2), 100);

        Assert.Equal($"wide.png 1/2 {Files} (1921 x 1080) 3 MB", titles.BaseTitle);
    }

    [Fact]
    public void GenerateTitleStrings_MissingFile_HasNoFileSize()
    {
        var file = new FileInfo(Path.Combine(_directory, "gone.jpg"));

        var titles = ImageTitleFormatter.GenerateTitleStrings(new ImageTitleInfo(file, 10, 10, 0, 2), 100);

        var tail = $" 1/2 {Files} (10 x 10, 1:1) ";
        Assert.Equal("gone.jpg" + tail, titles.BaseTitle);
        Assert.Equal("gone.jpg" + tail + " - PicView", titles.TitleWithAppName);
        Assert.Equal(file.FullName + tail, titles.FilePathTitle);
    }

    [Fact]
    public void GenerateTitleStrings_NameAlsoFoundInTheDetails_ReplacesEveryOccurrence()
    {
        // The full-path title has always replaced the name wherever the title holds it, the details included
        var file = CreateFile("x", 2048);

        var titles = ImageTitleFormatter.GenerateTitleStrings(new ImageTitleInfo(file, 4, 3, 0, 2), 100);

        Assert.Equal($"x 1/2 {Files} (4 x 3, 4:3) 2 KB", titles.BaseTitle);
        Assert.Equal(titles.BaseTitle.Replace("x", file.FullName), titles.FilePathTitle);
    }

    [Fact]
    public void GenerateTiffTitleStrings_PutsThePageAfterTheName()
    {
        var file = CreateFile("scan.tif", 1024 * 1024);

        var titles = ImageTitleFormatter.GenerateTiffTitleStrings(new ImageTitleInfo(file, 200, 100, 4, 5), 100, 1, 3);

        var tail = $" [2/3] 5/5 {Files} (200 x 100, 2:1) 1 MB";
        Assert.Equal("scan.tif" + tail, titles.BaseTitle);
        Assert.Equal("scan.tif" + tail + " - PicView", titles.TitleWithAppName);
        Assert.Equal(file.FullName + tail, titles.FilePathTitle);
    }

    [Fact]
    public void TryFormatReadableFileSize_WritesWhatGetReadableFileSizeReturns()
    {
        long[] sizes =
        [
            -1, 0, 1, 9, 10, 999, 1023, 1024, 1025, 1536, 10 * 1024 - 1, 1024 * 1024 - 1, 1024 * 1024,
            1024 * 1024 + 52429, 215_030, 3_481_600, 1023L * 1024 * 1024 + 1024 * 1024 - 1, 5L * 1024 * 1024 * 1024,
            long.MaxValue
        ];
        Span<char> buffer = stackalloc char[FileExtensions.MaxReadableFileSizeLength];

        foreach (var size in sizes)
        {
            Assert.True(size.TryFormatReadableFileSize(buffer, out var written));
            Assert.Equal(size.GetReadableFileSize(), new string(buffer[..written]));
        }

        Assert.False(1536L.TryFormatReadableFileSize(buffer[..^1], out var none));
        Assert.Equal(0, none);
    }

    [Theory]
    [InlineData(1920, 1080, ", 16:9")]
    [InlineData(4032, 3024, ", 4:3")]
    [InlineData(1, 1, ", 1:1")]
    [InlineData(48, 18, ", 8:3")]
    [InlineData(48, 17, ", 48:17")]
    [InlineData(1921, 1080, "")]
    [InlineData(0, 1080, "")]
    [InlineData(1920, 0, "")]
    public void TryFormatAspectRatio_WritesWhatFormatAspectRatioReturns(uint width, uint height, string expected)
    {
        Span<char> buffer = stackalloc char[AspectRatioFormatter.MaxAspectRatioLength];

        Assert.True(AspectRatioFormatter.TryFormatAspectRatio(width, height, buffer, out var written));

        Assert.Equal(expected, new string(buffer[..written]));
        Assert.Equal(expected, AspectRatioFormatter.FormatAspectRatio(width, height));
    }

    [Fact]
    public void GenerateTitleForSingleImage_GivesNameAndSize()
    {
        var titles = ImageTitleFormatter.GenerateTitleForSingleImage(1920, 1080, "Clipboard image", 50);

        Assert.Equal("Clipboard image (1920 x 1080, 16:9) , 50%", titles.BaseTitle);
        Assert.Equal("Clipboard image (1920 x 1080, 16:9) , 50% - PicView", titles.TitleWithAppName);
        Assert.Equal(titles.BaseTitle, titles.FilePathTitle);
    }

    [Fact]
    public void GenerateTitleForSideBySide_GivesBothImages()
    {
        var first = CreateFile("a.jpg", 1536);
        var second = CreateFile("b.png", 900);
        FileInfo[] files = [first, second];

        var titles = ImageTitleFormatter.GenerateTitleForSideBySide(
            new ImageTitleInfo(first, 1920, 1080, 0, 2), new ImageTitleInfo(second, 800, 600, 1, 2), 100, files);

        var firstDetails = $" (1920 x 1080, 16:9) 1{DecimalSeparator}5 KB ⇜ || ⇝ ";
        var secondDetails = $" (800 x 600, 4:3) 900 B [1 & 2 / 2 {Files}]";
        Assert.Equal("a.jpg" + firstDetails + "b.png" + secondDetails, titles.BaseTitle);
        Assert.Equal(titles.BaseTitle + " - PicView", titles.TitleWithAppName);
        Assert.Equal(first.FullName + firstDetails + second.FullName + secondDetails, titles.FilePathTitle);
    }

    [Fact]
    public void GenerateTitleForSideBySide_OneNameInsideTheOther_SwapsEachNameOnce()
    {
        // "1.jpg" is also the end of "11.jpg", and its path must not be written into the second name
        var first = CreateFile("1.jpg", 900);
        var second = CreateFile("11.jpg", 900);
        FileInfo[] files = [first, second];

        var titles = ImageTitleFormatter.GenerateTitleForSideBySide(
            new ImageTitleInfo(first, 800, 600, 0, 2), new ImageTitleInfo(second, 800, 600, 1, 2), 100, files);

        var firstDetails = " (800 x 600, 4:3) 900 B ⇜ || ⇝ ";
        var secondDetails = $" (800 x 600, 4:3) 900 B [1 & 2 / 2 {Files}]";
        Assert.Equal("1.jpg" + firstDetails + "11.jpg" + secondDetails, titles.BaseTitle);
        Assert.Equal(first.FullName + firstDetails + second.FullName + secondDetails, titles.FilePathTitle);
    }
}
