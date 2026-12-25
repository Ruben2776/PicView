using ImageMagick;
using PicView.Core.ViewModels;

namespace PicView.Tests.Resizing;

/// <summary>
/// The resize dialog's size asked for as a percentage of the image's, and the file types it shows.
/// </summary>
[Collection("Sequential")]
public class ResizeImageViewModelPercentageTests : IDisposable
{
    private readonly string _testDirectory = Path.Combine(Path.GetTempPath(), "PicViewResizePercentTests_" + Guid.NewGuid());
    private readonly List<IDisposable> _disposables = [];

    public ResizeImageViewModelPercentageTests()
    {
        SetDefaults();
        Directory.CreateDirectory(_testDirectory);
    }

    public void Dispose()
    {
        foreach (var disposable in _disposables)
        {
            disposable.Dispose();
        }

        try
        {
            Directory.Delete(_testDirectory, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Best effort: a background preload of the tab's folder can still hold a file for a moment
        }
    }

    [Fact]
    public async Task PercentWidth_Linked_SetsBothSidesPixelsAndTheHeightsPercentage()
    {
        var resizeVm = await CreateAsync(400, 200);
        resizeVm.IsPercentage.Value = true;

        resizeVm.PercentWidth.Value = "80";

        Assert.Equal(("320", "160"), (resizeVm.DesiredPixelWidth.Value, resizeVm.DesiredPixelHeight.Value));
        Assert.Equal("80", resizeVm.PercentHeight.Value);
    }

    [Fact]
    public async Task PercentHeight_Unlinked_SetsOnlyTheHeight()
    {
        var resizeVm = await CreateAsync(400, 200);
        resizeVm.IsPercentage.Value = true;
        resizeVm.ToggleAspectRatio();

        resizeVm.PercentHeight.Value = "25";

        Assert.Equal(("400", "50"), (resizeVm.DesiredPixelWidth.Value, resizeVm.DesiredPixelHeight.Value));
        Assert.Equal("100", resizeVm.PercentWidth.Value);
    }

    [Fact]
    public async Task SwitchingToPercentage_StartsFromThePixelsAskedFor()
    {
        var resizeVm = await CreateAsync(400, 200);
        resizeVm.IsKeepingAspectRatio.Value = false;
        resizeVm.DesiredPixelWidth.Value = "200";
        resizeVm.DesiredPixelHeight.Value = "50";

        resizeVm.IsPercentage.Value = true;

        Assert.Equal(("50", "25"), (resizeVm.PercentWidth.Value, resizeVm.PercentHeight.Value));
        Assert.Equal(("200", "50"), (resizeVm.DesiredPixelWidth.Value, resizeVm.DesiredPixelHeight.Value));
    }

    [Fact]
    public async Task PercentageThatIsNoNumber_LeavesThePixels()
    {
        var resizeVm = await CreateAsync(400, 200);
        resizeVm.IsPercentage.Value = true;

        resizeVm.PercentWidth.Value = "";

        Assert.Equal(("400", "200"), (resizeVm.DesiredPixelWidth.Value, resizeVm.DesiredPixelHeight.Value));
    }

    [Fact]
    public async Task LinkingAgainInPixels_SetsTheHeightFromTheWidth()
    {
        var resizeVm = await CreateAsync(400, 200);
        resizeVm.ToggleAspectRatio();
        resizeVm.DesiredPixelWidth.Value = "100";
        resizeVm.DesiredPixelHeight.Value = "100";

        resizeVm.ToggleAspectRatio();

        Assert.Equal(("100", "50"), (resizeVm.DesiredPixelWidth.Value, resizeVm.DesiredPixelHeight.Value));
    }

    [Theory]
    [InlineData(2, ".jpg", "JPG")]
    [InlineData(3, ".webp", "WEBP")]
    public async Task Conversion_ShowsTheFileTypeASaveWrites(int index, string _, string expected)
    {
        var resizeVm = await CreateAsync(4, 2);

        resizeVm.SelectedConversionIndex.Value = index;

        Assert.Equal(expected, resizeVm.OutputExtension.Value);
    }

    [Theory]
    [InlineData("80", true, 80)]
    [InlineData("80%", true, 80)]
    [InlineData(" 12.5 % ", true, 12.5)]
    [InlineData("0", false, 0)]
    [InlineData("-5", false, 0)]
    [InlineData("abc", false, 0)]
    [InlineData("", false, 0)]
    public void TryParsePercentage_ReadsAPositiveNumberWithOrWithoutPercentSign(string text, bool parsed, double expected)
    {
        Assert.Equal(parsed, ResizeImageViewModel.TryParsePercentage(text, out var percentage));
        if (parsed)
        {
            Assert.Equal(expected, percentage, 6);
        }
    }

    [Theory]
    [InlineData(4032u, 80, 3226u)]
    [InlineData(3, 50, 2u)]
    [InlineData(10, 1, 1u)]
    public void PixelsAt_RoundsAndIsAtLeastOne(uint pixels, double percentage, uint expected)
    {
        Assert.Equal(expected, ResizeImageViewModel.PixelsAt(pixels, percentage));
    }

    // A resize dialog for a width x height image the active tab loaded
    private async Task<ResizeImageViewModel> CreateAsync(uint width, uint height)
    {
        var path = Path.Combine(_testDirectory, "a.png");
        using (var image = new MagickImage(MagickColors.Red, width, height))
        {
            await image.WriteAsync(path, TestContext.Current.CancellationToken);
        }

        var (mainVm, tab) = await ResizeToolStub.CreateWindowAsync(path);
        _disposables.Add(mainVm);
        _disposables.Add(tab);
        var resizeVm = new ResizeToolStub().CreateFor(mainVm);
        _disposables.Add(resizeVm);
        return resizeVm;
    }
}
