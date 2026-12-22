using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.ImageHandling;
using PicView.Core.ImageDecoding;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.Svg;
using PicView.Core.Thumbnailing;
using PicView.Core.ViewModels;
using static PicView.Tests.UI.TabViewsHarness;
using FileHistoryItem = PicView.Avalonia.Views.UC.Interactable.FileHistoryItem;
using FileThumbnailToolTip = PicView.Avalonia.Views.UC.Decorations.FileThumbnailToolTip;

namespace PicView.Tests.UI;

[Collection("Sequential")]
public class FileHistoryItemTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".svg");

    public FileHistoryItemTests()
    {
        SetDefaults();
        TranslationManager.Init();
        File.WriteAllText(_path, "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"/>");
    }

    public void Dispose() => File.Delete(_path);

    [AvaloniaFact]
    public Task Tooltip_SvgFileWithItsDrawingInMemory_ShowsABitmapThumbnail()
        => WithWindowAsync(async (_, vm, tab) =>
        {
            // The open SVG and its preloaded neighbors are in the shared cache as the parsed drawing, which a
            // Thumbnail never hands out: the file is made into a bitmap instead
            var file = new FileInfo(_path);
            vm.WindowTabs.SharedCache!.Put(tab.Id, file, new ImageModel
            {
                FileInfo = file,
                Image = new SvgDrawing(10, 10, new SvgGroup(null, 1, null, [])),
                PixelWidth = 10,
                PixelHeight = 10,
                ImageType = ImageType.Svg
            });
            using var entry = new FileHistoryEntryViewModel();
            entry.Initialize(_path, file.Name, isPinned: false, isCurrentItem: true, index: 0, vm);
            var item = new FileHistoryItem { DataContext = entry };
            var made = await entry.GetThumbnail;

            // The tooltip's content takes its DataContext when it opens
            var tip = Assert.IsType<FileThumbnailToolTip>(ToolTip.GetTip(item.FindControl<Button>("MainButton")!));
            tip.DataContext = entry;
            Dispatcher.UIThread.RunJobs();

            var thumb = tip.FindControl<ThumbImage>("Thumb")!;
            Assert.IsAssignableFrom<Bitmap>(made);
            Assert.Same(made, thumb.Source);
        }, cache => new Thumbnails(new AvaloniaThumbnailDecoder(null), cache));
}
