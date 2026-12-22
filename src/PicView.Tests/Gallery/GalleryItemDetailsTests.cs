using PicView.Core.Extensions;
using PicView.Core.Gallery;
using PicView.Core.ViewModels;

namespace PicView.Tests.Gallery;

public class GalleryItemDetailsTests
{
    [Fact]
    public void SetDetails_NewDetails_ReplacesThemAndTheSizeText()
    {
        var item = new GalleryItemViewModel();
        var details = new GalleryFileDetails(300, 200);

        item.SetDetails(details);

        Assert.Same(details, item.Details);
        Assert.Equal(StringExtensions.CombineSize(300, 200), item.ImageSize.Value);
    }

    [Fact]
    public void ImageSize_ReadBeforeTheDetails_IsEmptyAndThenTellsOfThem()
    {
        var item = new GalleryItemViewModel();
        var size = item.ImageSize;
        var told = new List<string>();
        size.PropertyChanged += (_, e) => told.Add(e.PropertyName!);

        Assert.Empty(size.Value);
        item.SetDetails(new GalleryFileDetails(300, 200));

        Assert.Same(size, item.ImageSize);
        Assert.Equal(StringExtensions.CombineSize(300, 200), size.Value);
        Assert.Contains("Value", told);
    }

    [Fact]
    public void ImageSize_DetailsReplaced_TellsOfTheNewOnes()
    {
        var item = new GalleryItemViewModel();
        item.SetDetails(new GalleryFileDetails(300, 200));
        Assert.Equal(StringExtensions.CombineSize(300, 200), item.ImageSize.Value);

        item.SetDetails(new GalleryFileDetails(40, 50));

        Assert.Equal(StringExtensions.CombineSize(40, 50), item.ImageSize.Value);
    }

    [Fact]
    public async Task ImageSize_FirstReadWhileTheDetailsArrive_NeverStaysEmpty()
    {
        for (var i = 0; i < 2000; i++)
        {
            var item = new GalleryItemViewModel();
            using var start = new Barrier(2);
            var set = Task.Run(() =>
            {
                start.SignalAndWait();
                item.SetDetails(new GalleryFileDetails(300, 200));
            }, TestContext.Current.CancellationToken);
            start.SignalAndWait();
            var size = item.ImageSize;
            await set;

            Assert.Same(size, item.ImageSize);
            Assert.Equal(StringExtensions.CombineSize(300, 200), size.Value);
        }
    }

    [Fact]
    public void IsMotionPhoto_NeverSet_IsFalseAndStaysTheSameProperty()
    {
        var item = new GalleryItemViewModel();

        Assert.False(item.IsMotionPhoto.Value);
        Assert.Same(item.IsMotionPhoto, item.IsMotionPhoto);
    }

    [Fact]
    public void Dispose_ItemNeverShown_DoesNotThrow()
    {
        var item = new GalleryItemViewModel();
        item.SetDetails(new GalleryFileDetails(300, 200));

        item.Dispose();
    }
}
