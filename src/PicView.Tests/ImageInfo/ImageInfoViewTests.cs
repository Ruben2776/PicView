using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using ImageMagick;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Services;
using PicView.Avalonia.Views.Main;
using PicView.Core.ImageDecoding;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.ToolWindows;
using PicView.Core.ViewModels;
using PicView.Tests.Metadata;

namespace PicView.Tests.ImageInfo;

/// <summary>
/// How the Image Info view follows the active tab of its Main Window.
/// </summary>
[Collection("Sequential")]
public class ImageInfoViewTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"picview-image-info-{Guid.NewGuid():N}");

    // An A1111 prompt with a typo, a negative prompt and settings
    private const string SdPayload = "a catt\nNegative prompt: blurry\nSteps: 20, Sampler: Euler, CFG scale: 7, Seed: 1, Size: 8x8";

    public ImageInfoViewTests()
    {
        SetDefaults();
        TranslationManager.LoadLanguage("en");
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        Directory.Delete(_directory, true);
        GC.SuppressFinalize(this);
    }

    [AvaloniaFact]
    public void SwitchingToATabWithAnImage_WhenOpenedFromABlankTab_ShowsThatImagesValues()
    {
        var vm = CreateViewModel();
        var imageTab = vm.WindowTabs.ActiveTab.CurrentValue;
        imageTab.Display(Image("a.jpg", 640, 480));
        var blankTab = vm.WindowTabs.CreateTab();
        Assert.Same(blankTab, vm.WindowTabs.ActiveTab.CurrentValue);

        var window = new Window { Content = new ImageInfoView { DataContext = vm } };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(0u, vm.Exif!.PixelWidth.Value);

            vm.WindowTabs.SelectTab(imageTab);

            Assert.True(WaitFor(() => vm.Exif.PixelWidth.Value == 640),
                "The Image Info view should show the image of the tab switched to");
        }
        finally
        {
            Close(window, vm);
        }
    }

    [AvaloniaFact]
    public void SwitchingToAnotherTabWithAnImage_ShowsThatImagesValues()
    {
        var vm = CreateViewModel();
        var firstTab = vm.WindowTabs.ActiveTab.CurrentValue;
        firstTab.Display(Image("a.jpg", 640, 480));
        var secondTab = vm.WindowTabs.CreateTab();
        secondTab.Display(Image("b.jpg", 800, 600));
        vm.WindowTabs.SelectTab(firstTab);

        var window = new Window { Content = new ImageInfoView { DataContext = vm } };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.True(WaitFor(() => vm.Exif!.PixelWidth.Value == 640),
                "The Image Info view should show the active tab's image when it opens");

            vm.WindowTabs.SelectTab(secondTab);

            Assert.True(WaitFor(() => vm.Exif!.PixelWidth.Value == 800),
                "The Image Info view should show the image of the tab switched to");
        }
        finally
        {
            Close(window, vm);
        }
    }

    [AvaloniaFact]
    public void NavigatingInABackgroundTab_KeepsTheActiveTabsValues()
    {
        var vm = CreateViewModel();
        var firstTab = vm.WindowTabs.ActiveTab.CurrentValue;
        firstTab.Display(Image("a.jpg", 640, 480));
        var secondTab = vm.WindowTabs.CreateTab();
        secondTab.Display(Image("b.jpg", 800, 600));

        var window = new Window { Content = new ImageInfoView { DataContext = vm } };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.True(WaitFor(() => vm.Exif!.PixelWidth.Value == 800),
                "The Image Info view should show the active tab's image when it opens");

            firstTab.Display(Image("c.jpg", 320, 240));

            Assert.False(WaitFor(() => vm.Exif!.PixelWidth.Value == 320, TimeSpan.FromMilliseconds(300)),
                "The Image Info view should not show an image shown in a tab that is not active");
            Assert.Equal(800u, vm.Exif!.PixelWidth.Value);
        }
        finally
        {
            Close(window, vm);
        }
    }

    [AvaloniaFact]
    public void ShowingAClipboardImage_ShowsItsDimensions()
    {
        var vm = CreateViewModel();
        var tab = vm.WindowTabs.ActiveTab.CurrentValue;
        tab.Display(Image("a.jpg", 640, 480));

        var window = new Window { Content = new ImageInfoView { DataContext = vm } };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.True(WaitFor(() => vm.Exif!.PixelWidth.Value == 640),
                "The Image Info view should show the active tab's image when it opens");

            tab.DisplaySingleImage(new ImageModel { PixelWidth = 300, PixelHeight = 200, ImageType = ImageType.Bitmap },
                SingleImageType.Clipboard, "Clipboard");

            Assert.True(WaitFor(() => vm.Exif!.PixelWidth.Value == 300),
                "The Image Info view should show the clipboard image's width");
            Assert.Equal(200u, vm.Exif!.PixelHeight.Value);
        }
        finally
        {
            Close(window, vm);
        }
    }

    [AvaloniaFact]
    public void SwitchingToABlankTab_ClearsTheValues()
    {
        var vm = CreateViewModel();
        vm.WindowTabs.ActiveTab.CurrentValue.Display(Image("a.jpg", 640, 480));

        var window = new Window { Content = new ImageInfoView { DataContext = vm } };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.True(WaitFor(() => vm.Exif!.PixelWidth.Value == 640),
                "The Image Info view should show the active tab's image when it opens");

            vm.WindowTabs.CreateTab();

            Assert.True(WaitFor(() => vm.Exif!.PixelWidth.Value == 0),
                "The Image Info view should show nothing for a blank tab");
        }
        finally
        {
            Close(window, vm);
        }
    }

    [AvaloniaFact]
    public void ResetCrosses_ShowOnlyWhileTheSizeDiffersFromTheImages()
    {
        var vm = CreateViewModel();
        vm.WindowTabs.ActiveTab.CurrentValue.Display(ImageToResize("a.jpg", 640, 480));
        var (view, window) = ShowWithSize(vm, 640);
        try
        {
            Assert.False(view.ResetPixelWidthButton.IsVisible);
            Assert.False(view.ResetPixelHeightButton.IsVisible);
            var boxHeight = view.PixelWidthTextBox.Bounds.Height;

            TypeWidth(view, "320");

            Assert.Equal("240", view.PixelHeightTextBox.Text);
            Assert.True(view.ResetPixelWidthButton.IsEffectivelyVisible);
            Assert.True(view.ResetPixelHeightButton.IsEffectivelyVisible);
            Assert.Equal(TranslationManager.Translation.Reset, ToolTip.GetTip(view.ResetPixelWidthButton));
            Assert.Equal(TranslationManager.Translation.Reset, ToolTip.GetTip(view.ResetPixelHeightButton));

            // Right-aligned in the vertical center, without making the box taller
            var box = view.PixelWidthTextBox;
            var button = view.ResetPixelWidthButton;
            var center = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), box)!.Value;
            Assert.Equal(boxHeight, box.Bounds.Height);
            Assert.Equal(box.Bounds.Height / 2, center.Y, precision: 0);
            Assert.InRange(center.X, box.Bounds.Width - 25, box.Bounds.Width);

            TypeWidth(view, "640");

            Assert.False(view.ResetPixelWidthButton.IsVisible);
            Assert.False(view.ResetPixelHeightButton.IsVisible);
        }
        finally
        {
            Close(window, vm);
        }
    }

    // The two sizes follow each other, so either cross puts both back
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void ClickingAResetCross_PutsTheImagesSizeBack(bool isWidth)
    {
        var vm = CreateViewModel();
        vm.WindowTabs.ActiveTab.CurrentValue.Display(ImageToResize("a.jpg", 640, 480));
        var (view, window) = ShowWithSize(vm, 640);
        try
        {
            Assert.True(WaitFor(() => vm.Exif!.PrintSizeCm.Value is not null));
            var printSize = vm.Exif!.PrintSizeCm.Value;
            TypeWidth(view, "320");
            Assert.NotEqual(printSize, vm.Exif.PrintSizeCm.Value);

            var button = isWidth ? view.ResetPixelWidthButton : view.ResetPixelHeightButton;
            var point = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal("640", view.PixelWidthTextBox.Text);
            Assert.Equal("480", view.PixelHeightTextBox.Text);
            Assert.Equal(printSize, vm.Exif.PrintSizeCm.Value);
            Assert.False(view.ResetPixelWidthButton.IsVisible);
            Assert.False(view.ResetPixelHeightButton.IsVisible);
        }
        finally
        {
            Close(window, vm);
        }
    }

    // As after a resize: the size typed is now the image's own, though the text of the boxes did not change
    [AvaloniaFact]
    public void ResetCrosses_HideWhenTheImageTakesTheTypedSize()
    {
        var vm = CreateViewModel();
        var tab = vm.WindowTabs.ActiveTab.CurrentValue;
        tab.Display(ImageToResize("a.jpg", 640, 480));
        var (view, window) = ShowWithSize(vm, 640);
        try
        {
            TypeWidth(view, "320");
            Assert.True(view.ResetPixelWidthButton.IsVisible);

            tab.Display(ImageToResize("b.jpg", 320, 240));

            Assert.True(WaitFor(() => !view.ResetPixelWidthButton.IsVisible && !view.ResetPixelHeightButton.IsVisible));
            Assert.Equal("320", view.PixelWidthTextBox.Text);
        }
        finally
        {
            Close(window, vm);
        }
    }

    private static (ImageInfoView View, Window Window) ShowWithSize(MainWindowViewModel vm, uint width)
    {
        vm.Translation.UpdateLanguage();
        var view = new ImageInfoView { DataContext = vm };
        var window = new Window { Content = view, Width = 700, Height = 900 };
        window.Show();
        Assert.True(WaitFor(() => vm.Exif!.PixelWidth.Value == width && view.PixelWidthTextBox.Text == width.ToString()));
        return (view, window);
    }

    // With an image in the model, without which the size boxes are disabled, and a DPI, without which there is no print size
    private ImageModel ImageToResize(string name, uint width, uint height)
    {
        var model = Image(name, width, height);
        model.Image = new object();
        using var image = new MagickImage(model.FileInfo!.FullName);
        image.Density = new Density(300, 300, DensityUnit.PixelsPerInch);
        image.Write(model.FileInfo.FullName);
        return model;
    }

    private static void TypeWidth(ImageInfoView view, string text)
    {
        view.PixelWidthTextBox.Text = text;
        view.PixelWidthTextBox.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, Key = Key.D0 });
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void EnterInTheRenameBoxes_ForAClipboardImage_DoesNothing()
    {
        var vm = CreateViewModel();
        vm.WindowTabs.ActiveTab.CurrentValue.DisplaySingleImage(
            new ImageModel { PixelWidth = 300, PixelHeight = 200, ImageType = ImageType.Bitmap },
            SingleImageType.Clipboard, "Clipboard");

        var view = new ImageInfoView { DataContext = vm };
        var window = new Window { Content = view };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.True(WaitFor(() => vm.Exif!.PixelWidth.Value == 300));

            Assert.False(view.FileNameTextBox.IsEnabled);
            Assert.False(view.DirectoryNameTextBox.IsEnabled);
            Assert.False(view.FullPathTextBox.IsEnabled);

            // A key reaching the handlers anyway must not throw on the missing file
            view.FileNameTextBox.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            view.DirectoryNameTextBox.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            Dispatcher.UIThread.RunJobs();
        }
        finally
        {
            Close(window, vm);
        }
    }

    [AvaloniaFact]
    public void PickingAnotherOrientation_GoesBackToTheFilesOrientation()
    {
        var vm = CreateViewModel();
        var path = Path.Combine(_directory, "turned.jpg");
        using (var image = new MagickImage(MagickColors.White, 1, 1))
        {
            image.Format = MagickFormat.Jpeg;
            var profile = new ExifProfile();
            profile.SetValue(ExifTag.Orientation, (ushort)6);
            image.SetProfile(profile);
            image.Orientation = Orientation.RightTop;
            image.Write(path);
        }
        vm.WindowTabs.ActiveTab.CurrentValue.Display(new ImageModel { FileInfo = new FileInfo(path), PixelWidth = 1, PixelHeight = 1 });

        var view = new ImageInfoView { DataContext = vm };
        var window = new Window { Content = view };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.True(WaitFor(() => view.OrientationBox.SelectedIndex > 0));
            var fileIndex = view.OrientationBox.SelectedIndex;

            view.OrientationBox.SelectedIndex = fileIndex == 1 ? 2 : 1;

            Assert.True(WaitFor(() => view.OrientationBox.SelectedIndex == fileIndex),
                "A read-only dropdown should go back to the file's value");
            Assert.Equal(fileIndex, vm.Exif!.Orientation.SelectedIndex.Value);
        }
        finally
        {
            Close(window, vm);
        }
    }

    // An A1111 JPEG, whose UserComment holds the AI Metadata: the Prompt box and the Comment box both edit that tag
    [AvaloniaFact]
    public void ImageInfoView_A1111Jpeg_EnablesTheAiMetadataAndLabelsTheCommentAsPrompt()
    {
        var vm = CreateViewModel();
        var path = SdTestFiles.WriteJpegWithUserComment(SdTestFiles.AsciiUserComment(SdPayload));
        vm.WindowTabs.ActiveTab.CurrentValue.Display(new ImageModel { FileInfo = new FileInfo(path), PixelWidth = 8, PixelHeight = 8 });

        var view = new ImageInfoView { DataContext = vm };
        var window = new Window { Content = view };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.True(WaitFor(() => view.SdPromptBox.Text == "a catt"),
                "The Prompt box should show the image's prompt");

            Assert.True(view.SdMetadataPanel.IsEffectivelyVisible);
            Assert.True(view.SdMetadataPanel.IsEffectivelyEnabled);
            Assert.False(view.SdPromptBox.IsReadOnly);
            Assert.True(view.SdPromptBox.IsEffectivelyVisible);

            Assert.True(view.CommentBox.IsEffectivelyVisible);
            Assert.Equal("Comment/Prompt", CommentLabel(view).Text);
        }
        finally
        {
            Close(window, vm);
            File.Delete(path);
        }
    }

    // An ordinary photo hides nothing: the AI Metadata section shows, disabled, between the Color and Camera sections
    [AvaloniaFact]
    public void ImageInfoView_OrdinaryPhoto_ShowsEveryRowAndDisablesTheAiMetadata()
    {
        var vm = CreateViewModel();
        vm.WindowTabs.ActiveTab.CurrentValue.Display(Image("photo.jpg", 640, 480));

        var view = new ImageInfoView { DataContext = vm };
        var window = new Window { Content = view };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.True(WaitFor(() => vm.Exif!.PixelWidth.Value == 640));

            Assert.True(view.SdMetadataPanel.IsEffectivelyVisible);
            Assert.False(view.SdMetadataPanel.IsEffectivelyEnabled);
            Assert.False(vm.Exif!.IsSdMetadataAvailable.Value);

            Control[] photoRows =
            [
                view.SizeMpTextBox, view.ResolutionTextBlock, view.PrintSizeCmTextBox, view.PrintSizeInchTextBox,
                view.DateTakenBox, view.AuthorsBox, view.CopyRightBox, view.SoftwareBox, view.CommentBox
            ];
            foreach (var row in photoRows)
            {
                Assert.True(row.IsEffectivelyVisible, $"{row.Name} should be visible");
            }

            Assert.Equal("Comment", CommentLabel(view).Text);

            var sections = view.MainContainer.Children;
            var color = sections.IndexOf(SectionOf(view, view.ColorRepresentationBox));
            var ai = sections.IndexOf(view.SdMetadataPanel);
            var camera = sections.IndexOf(SectionOf(view, view.CameraMakerBox));
            Assert.Equal(color + 1, ai);
            Assert.Equal(ai + 1, camera);
        }
        finally
        {
            Close(window, vm);
        }
    }

    // As the Remove image data button of each platform's window: only where the metadata can be written
    [AvaloniaTheory]
    [InlineData("photo.jpg", true)]
    [InlineData("drawing.svg", false)]
    [InlineData("animated.webp", false)]
    [InlineData("animated.png", false)]
    public void RemoveImageDataMenuItem_IsEnabledOnlyWhereTheMetadataCanBeWritten(string name, bool isEnabled)
    {
        var vm = CreateViewModel();
        vm.WindowTabs.ActiveTab.CurrentValue.Display(isEnabled ? Image(name, 640, 480) : Unwritable(name, 640, 480));

        var view = new ImageInfoView { DataContext = vm };
        // The menu opens in the overlay, which a window without the theme does not have
        var layers = new VisualLayerManager { EnableOverlayLayer = true, Child = view };
        typeof(VisualLayerManager)
            .GetProperty("EnablePopupOverlayLayer", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(layers, true);
        var window = new Window { Content = layers };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.True(WaitFor(() => vm.Exif!.PixelWidth.Value == 640));

            view.MainContextMenu.Open();
            Dispatcher.UIThread.RunJobs();

            Assert.True(view.MainContextMenu.IsOpen);
            Assert.Equal(isEnabled, view.RemoveImageDataMenuItem.IsEffectivelyEnabled);
            Assert.Equal(isEnabled, view.AuthorsBox.IsEffectivelyEnabled);
        }
        finally
        {
            view.MainContextMenu.Close();
            Close(window, vm);
        }
    }

    // A photo with no EXIF has no Date Taken: the box stays blank instead of showing the current date
    [AvaloniaFact]
    public void ImageInfoView_PhotoWithoutExif_LeavesDateTakenBlank()
    {
        var vm = CreateViewModel();
        vm.WindowTabs.ActiveTab.CurrentValue.Display(Image("photo.jpg", 640, 480));

        var view = new ImageInfoView { DataContext = vm };
        var window = new Window { Content = view };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.True(WaitFor(() => vm.Exif!.PixelWidth.Value == 640));
            Dispatcher.UIThread.RunJobs();

            Assert.Null(vm.Exif!.DateTaken.Value);
            Assert.Null(view.DateTakenBox.SelectedDateTime);
            var input = view.DateTakenBox.DateBox;
            Assert.Null(input.SelectedDateTime);
            foreach (var box in new[] { input.YearBox, input.MonthBox, input.DayBox, input.HourBox, input.MinuteBox })
            {
                Assert.True(string.IsNullOrEmpty(box!.Text), $"Text was '{box.Text}'");
                Assert.True(string.IsNullOrEmpty(box.PlaceholderText), $"Placeholder was '{box.PlaceholderText}'");
            }
        }
        finally
        {
            Close(window, vm);
        }
    }

    // The label in front of the Comment box
    [AvaloniaFact]
    public void DockedWithRoom_LaysItsRowsOutInTwoColumns()
    {
        var vm = CreateViewModel();
        var (view, window) = Dock(vm, 2400);
        try
        {
            Assert.True(WaitFor(() => RowCount(view) < VisibleItemCount(view)),
                "Docked at its preferred width, Image Info should lay its rows out in two columns");
        }
        finally
        {
            Close(window, vm);
        }
    }

    [AvaloniaFact]
    public void DockedAtItsMinimum_LaysItsRowsOutInOneColumn_ThatFitsTheView()
    {
        var vm = CreateViewModel();
        var minimum = WindowInitializer.ImageInfoDockedWidth.Minimum;
        // The tool's minimum, its edge line and the image's least room
        var (view, window) = Dock(vm, minimum + ToolWindowDock.EdgeLineThickness + 100);
        try
        {
            Assert.True(WaitFor(() => view.Bounds.Width > 0 && RowCount(view) == VisibleItemCount(view)));
            Assert.Equal(minimum, view.Bounds.Width, precision: 6);
            Assert.True(view.FileNameTextBox.Bounds.Right <= view.Bounds.Width);
        }
        finally
        {
            Close(window, vm);
        }
    }

    // The view docked at the left of a Main Window this wide, as the Image Info tool docks it
    private static (ImageInfoView View, Window Window) Dock(MainWindowViewModel vm, double width)
    {
        var view = new ImageInfoView { DataContext = vm };
        var dock = new ToolWindowDock { ShowsHandles = false };
        dock.Children.Add(new Border());
        var window = new Window { Content = dock, Width = width, Height = 900 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        dock.Dock(view, ToolWindowEdge.Left, null, canResize: false, WindowInitializer.ImageInfoDockedWidth);
        return (view, window);
    }

    // The rows of the first section, which wrap two to a line when the view is wide enough
    private static int RowCount(ImageInfoView view) =>
        FirstSection(view).Children.Where(row => row.IsVisible).Select(row => row.Bounds.Y).Distinct().Count();

    private static int VisibleItemCount(ImageInfoView view) => FirstSection(view).Children.Count(row => row.IsVisible);

    private static WrapPanel FirstSection(ImageInfoView view) => (WrapPanel)view.MainContainer.Children[0];

    private static TextBlock CommentLabel(ImageInfoView view) =>
        ((StackPanel)view.CommentBox.Parent!).Children.OfType<TextBlock>().First();

    // The child of MainContainer that holds control
    private static Control SectionOf(ImageInfoView view, Control control)
    {
        var current = control;
        while (current.Parent is Control parent && !ReferenceEquals(parent, view.MainContainer))
        {
            current = parent;
        }

        return current;
    }

    // Set up as the window opener does it, with the Exif and Info Window view models the view reads
    private static MainWindowViewModel CreateViewModel()
    {
        var core = new CoreViewModel(null, _ => new ImageModel());
        var vm = new MainWindowViewModel(core, core.Translation, core.AppSettings, core.GallerySettings)
        {
            Exif = new ExifViewModel()
        };
        vm.InfoWindow = new ImageInfoWindowViewModel(vm);
        return vm;
    }

    private static void Close(Window window, MainWindowViewModel vm)
    {
        window.Close();
        vm.Exif?.Dispose();
        vm.InfoWindow?.Dispose();
    }

    // A real file, as the view reads its size
    private ImageModel Image(string name, uint width, uint height)
    {
        var path = Path.Combine(_directory, name);
        using (var image = new MagickImage(MagickColors.White, 1, 1))
        {
            image.Format = MagickFormat.Jpeg;
            image.Write(path);
        }
        return new ImageModel { FileInfo = new FileInfo(path), PixelWidth = width, PixelHeight = height };
    }

    // An SVG or an animation, by the extension of its name: writing its metadata would damage it
    private ImageModel Unwritable(string name, uint width, uint height)
    {
        var path = Path.Combine(_directory, name);
        switch (Path.GetExtension(name))
        {
            case ".webp":
                AnimatedTestFiles.WriteWebP(path, "a cat");
                break;
            case ".png":
                AnimatedTestFiles.WritePng(path, "a cat");
                break;
            default:
                File.WriteAllText(path,
                    "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"640\" height=\"480\"><rect width=\"640\" height=\"480\"/></svg>");
                break;
        }

        return new ImageModel { FileInfo = new FileInfo(path), PixelWidth = width, PixelHeight = height };
    }

    // The values are read off the UI thread and set back on it, so the dispatcher runs while waiting
    private static bool WaitFor(Func<bool> condition, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(5));
        while (DateTime.UtcNow < deadline)
        {
            Dispatcher.UIThread.RunJobs();
            if (condition())
            {
                return true;
            }
            Thread.Sleep(10);
        }
        return condition();
    }
}
