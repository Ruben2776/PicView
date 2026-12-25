using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.FileSystem;
using PicView.Avalonia.Views.Main;
using PicView.Avalonia.Views.UC.Buttons;
using PicView.Avalonia.Views.UC.PopUps;
using PicView.Core.Config;
using PicView.Core.FileSearch;
using PicView.Core.IPlatform;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.Titles;
using PicView.Core.ViewModels;
using PicView.Tests.Navigation;
using PicView.Tests.WindowBehavior;
using static PicView.Tests.UI.InterfaceDirectionTests;
using static PicView.Tests.UI.RightToLeftLayoutTests;
using static PicView.Tests.UI.TabViewsHarness;
using EditableTitlebar = PicView.Avalonia.Views.UC.Interactable.EditableTitlebar;
using FavoriteItem = PicView.Avalonia.Views.UC.Interactable.FavoriteItem;
using FileHistoryItem = PicView.Avalonia.Views.UC.Interactable.FileHistoryItem;
using FileThumbnailToolTip = PicView.Avalonia.Views.UC.Decorations.FileThumbnailToolTip;
using GalleryItem = PicView.Avalonia.Views.Gallery.GalleryItem;

namespace PicView.Tests.UI;

/// <summary>
/// A value that is not a sentence, such as a name, a path, a size, a coordinate or a signed number, reads left to right
/// in a right to left interface. There its digits and signs would change places: "001.jpg" would read "jpg.001".
/// </summary>
[Collection("Sequential")]
public sealed class RightToLeftValueTests : IDisposable
{
    private const string Name = "001.jpg";
    private const string NetworkPath = @"\\server\תמונות";

    private readonly LanguageModel _previous = TranslationManager.Translation;

    public RightToLeftValueTests()
    {
        SetDefaults();
        TranslationManager.Init();
    }

    public void Dispose()
    {
        // Loading is what sets the language's direction
        TranslationManager.LoadLanguage("en");
        TranslationManager.Swap(_previous);
    }

    [AvaloniaTheory]
    [InlineData("FileNameTextBox", Name)]
    [InlineData("ResolutionTextBox", "300 x 72 דפי")]
    [InlineData("PrintSizeCmTextBox", "10 x 20 סמ")]
    [InlineData("PrintSizeInchTextBox", "4 x 8 אינץ")]
    // The slashes of a network path have no direction of their own
    [InlineData("DirectoryNameTextBox", NetworkPath)]
    [InlineData("FullPathTextBox", NetworkPath + @"\" + Name)]
    [InlineData("FileSizeBox", "1.5 MB")]
    [InlineData("LatitudeBox", "32°5'7.2\"N")]
    [InlineData("LongitudeBox", "34°46'54.1\"E")]
    [InlineData("ExposureBiasBox", "-0.7")]
    [InlineData("BrightnessBox", "-1.3")]
    [InlineData("LensModelBox", "24.0-70.0 mm f/2.8")]
    public void ImageInfo_Values_ReadLeftToRight(string box, string text) => RightToLeft(() =>
        WithWindow((window, vm, _) => AssertReadsLeftToRight(ShowImageInfo(window, vm, box, text))));

    [AvaloniaFact]
    public void ImageInfo_NumberWithATranslatedUnit_ReadsAsTheLanguage() => RightToLeft(() =>
        WithWindow((window, vm, _) =>
        {
            var layout = ShowImageInfo(window, vm, "SizeMpTextBox", "3.2 מגה");
            Assert.True(XOf(layout, 0) > XOf(layout, "3.2 מגה".Length - 1));
        }));

    [AvaloniaFact]
    public void OutputFolderAndFileToolTip_ReadLeftToRight() => RightToLeft(() => WithWindow((window, vm, _) =>
    {
        var batch = new BatchResizeView { DataContext = vm.Core };
        window.Content = batch;
        Settle(window);
        AssertReadsLeftToRight(Type(batch.FindControl<TextBox>("OutputFolderTextBox")!, NetworkPath));

        var tip = new FileThumbnailToolTip { FilePath = NetworkPath };
        window.Content = tip;
        Settle(window);
        AssertReadsLeftToRight(TextBlockOf(tip, NetworkPath).TextLayout);
    }));

    [AvaloniaFact]
    public void About_CopyrightAndVersion_ReadLeftToRight() => RightToLeft(() => WithWindow((window, vm, _) =>
    {
        var about = new AboutView { DataContext = vm.Core };
        window.Content = about;
        Settle(window);

        var copyright = about.GetVisualDescendants().OfType<TextBlock>()
            .Single(static t => t.Text?.Contains('©', StringComparison.Ordinal) is true);
        AssertReadsLeftToRight(copyright.TextLayout);
        var version = about.FindControl<TextBlock>("AppVersion")!;
        version.Text = "6.0.0-development-build";
        Settle(window);
        AssertReadsLeftToRight(version.TextLayout);
    }));

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void BatchResizeFiles_ReadLeftToRightAndStartAtTheRight(bool isFiltering) => RightToLeft(() =>
        WithWindow((window, vm, _) =>
        {
            var job = NewBatchResize();
            job.SelectedFiles.Value.Add(new FileInfo(Name));
            job.FilteredFiles.Value.Add(new FileInfo(Name));
            job.IsFiltering.Value = isFiltering;
            vm.Core.BatchResize = job;
            var batch = new BatchResizeView { DataContext = vm.Core };
            window.Width = 700;
            window.Height = 700;
            window.Content = batch;
            batch.FindControl<TabItem>("SelectFilesTabItem")!.IsSelected = true;
            Settle(window);

            var name = batch.GetVisualDescendants().OfType<TextBlock>()
                .Single(static t => t.Text is Name && t.IsEffectivelyVisible);
            AssertReadsLeftToRight(name.TextLayout);
            var button = name.FindAncestorOfType<Button>()!;
            Assert.InRange(LeftOf(button, window) + button.Bounds.Width - EndOf(name, window), 0, 20);
        }));

    [AvaloniaFact]
    public void BatchResizeLog_ReadsLeftToRightAndStartsAtTheRight() => RightToLeft(() => WithWindow((window, vm, _) =>
    {
        var job = NewBatchResize();
        job.IsRunning.Value = true;
        job.ProcessedFiles.Value.Add(new BatchLogEntry { FileName = Name, OldSize = "1.5 MB", NewSize = "900 KB" });
        vm.Core.BatchResize = job;
        var batch = new BatchResizeView { DataContext = vm.Core };
        window.Width = 700;
        window.Height = 700;
        window.Content = batch;
        Settle(window);

        var name = TextBlockOf(batch, Name);
        TextBlock[] texts = [name, TextBlockOf(batch, "1.5 MB"), TextBlockOf(batch, "900 KB")];
        Assert.All(texts, static text => AssertReadsLeftToRight(text.TextLayout));

        // The columns are 65 wide with 10 between them, counted from the row's left edge, as the last is there
        var row = LeftOf(name.FindAncestorOfType<Grid>()!, window);
        Assert.Equal(row + name.FindAncestorOfType<Grid>()!.Bounds.Width, EndOf(name, window), 1d);
        Assert.Equal(row + 65 + 10 + 65, EndOf(texts[1], window), 1d);
        Assert.Equal(row + 65, EndOf(texts[2], window), 1d);
    }));

    [AvaloniaFact]
    public void ResizeInfo_Sizes_ReadLeftToRight() => RightToLeft(() =>
    {
        var view = new SingleImageResizeView();
        Show(view, _ =>
        {
            var texts = view.GetVisualDescendants().OfType<TextBlock>().ToArray();
            var sizes = texts
                .Where(static t => t.Inlines is { } runs && runs.OfType<Run>().Any(static run => run.Text is " x ")).ToArray();
            var fileSizes = texts
                .Where(static t => Grid.GetColumn(t) is 1 && t.Parent is Grid grid && grid.Classes.Contains("infoValues"))
                .ToArray();
            Assert.Equal((2, 2), (sizes.Length, fileSizes.Length));
            foreach (var size in sizes)
            {
                var runs = size.Inlines!.OfType<Run>().ToArray();
                (runs[0].Text, runs[^1].Text) = ("400", "300");
            }

            foreach (var size in fileSizes)
            {
                size.Text = "1.5 MB";
            }

            Dispatcher.UIThread.RunJobs();
            Assert.All([.. sizes, .. fileSizes], static size => AssertReadsLeftToRight(size.TextLayout));
        });
    });

    [AvaloniaFact]
    public void Tab_FileName_ReadsLeftToRightAndStartsAtTheRight() => RightToLeft(() => WithWindow((window, _, _) =>
    {
        var text = ShowTab(window, out Control tab);
        text.Text = Name;
        var tip = Assert.IsAssignableFrom<Panel>(ToolTip.GetTip(text.FindAncestorOfType<DockPanel>()!));
        var tipText = tip.Children.OfType<TextBlock>().Single();
        Settle(window);
        AssertReadsLeftToRight(text.TextLayout);
        // Its margin and that of the tab
        Assert.InRange(LeftOf(tab, window) + tab.Bounds.Width - EndOf(text, window), 0, 20);

        window.Content = new Border { Child = tip };
        tipText.Text = Name;
        Settle(window);
        AssertReadsLeftToRight(tipText.TextLayout);
    }));

    [AvaloniaFact]
    public void Tab_WhileLoading_TheDotsComeAfterTheWord() => InHebrew(() => WithWindow((window, vm, _) =>
    {
        var text = ShowTab(window, out Control _);
        vm.WindowTabs.Tabs.Value[0].SetLoading();
        Settle(window);

        var dots = text.Text!.IndexOf("...", StringComparison.Ordinal);
        Assert.True(dots > 0, text.Text);
        Assert.True(XOf(text.TextLayout, dots) < XOf(text.TextLayout, 0));
    }));

    [AvaloniaFact]
    public void Title_FileName_ReadsLeftToRight() => InHebrew(() =>
    {
        var file = new FileInfo(Path.Combine(Path.GetTempPath(), Name));
        var title = ImageTitleFormatter.GenerateTitleStrings(new ImageTitleInfo(file, 1920, 1080, 2, 10), 100).BaseTitle;
        var text = new TextBlock { Text = title };
        Show(text, _ =>
        {
            var start = title.IndexOf(Name, StringComparison.Ordinal);
            Assert.True(XOf(text.TextLayout, start) < XOf(text.TextLayout, start + Name.Length - 1));
            // The title itself is a sentence, so it goes on at the left of the name
            Assert.True(XOf(text.TextLayout, title.IndexOf("3/10", StringComparison.Ordinal)) < XOf(text.TextLayout, start));
        });
    });

    [AvaloniaFact]
    public void TitleBar_RenameBox_ReadsLeftToRight() => RightToLeft(() => WithWindow((window, vm, _) =>
    {
        var title = new EditableTitlebar { DataContext = vm };
        window.Content = title;
        vm.IsEditableTitlebarOpen.Value = true;
        Settle(window);
        AssertReadsLeftToRight(Type(title.TextBox, Name));
    }));

    [AvaloniaFact]
    public void Dialogs_NamesAndPaths_ReadLeftToRight() => RightToLeft(() => WithWindow((window, vm, _) =>
    {
        var rename = new RenameDialog { DataContext = vm };
        var favorite = new FavoriteDialog(null) { DataContext = vm };
        window.Content = new StackPanel { Children = { rename, favorite } };
        Settle(window);
        AssertReadsLeftToRight(Type(rename.RenameBox, Name));
        AssertReadsLeftToRight(Type(favorite.PathBox, NetworkPath));
    }));

    [AvaloniaFact]
    public void DeleteDialog_KeepsTheNameInOrderAndTheQuestionMarkAfterIt() => InHebrew(() =>
        WithWindow((window, vm, _) =>
        {
            var dialog = new DeleteDialog("?", Name, recycle: true, static () => Task.CompletedTask) { DataContext = vm };
            window.Content = dialog;
            Settle(window);

            var prompt = dialog.PromptFileName;
            var start = prompt.Text!.IndexOf(Name, StringComparison.Ordinal);
            Assert.True(XOf(prompt.TextLayout, start) < XOf(prompt.TextLayout, start + Name.Length - 1));
            Assert.True(XOf(prompt.TextLayout, prompt.Text.Length - 1) < XOf(prompt.TextLayout, start));
        }));

    [AvaloniaFact]
    public void SearchResult_FileName_ReadsLeftToRightAndStartsAtTheRight() => RightToLeft(() => WithWindow((window, _, _) =>
    {
        var text = ShowSearchResult(window, out var list);
        Assert.Equal(FlowDirection.LeftToRight, text.FlowDirection);
        Assert.InRange(LeftOf(list, window) + list.Bounds.Width - LeftOf(text, window) - text.Bounds.Width, 0, 20);
    }));

    [AvaloniaFact]
    public void FileHistoryItem_FileName_ReadsLeftToRight() => RightToLeft(() => WithWindow((window, vm, _) =>
        AssertReadsLeftToRight(TextBlockOf(ShowHistoryItem(window, vm), Name).TextLayout)));

    [AvaloniaFact]
    public void FileHistoryItem_IsSpacedAsInALeftToRightLanguage() => WithWindow((window, vm, _) =>
    {
        var item = ShowHistoryItem(window, vm);
        var button = item.FindControl<Button>("MainButton")!;
        var (index, name) = (TextBlockOf(item, "3"), TextBlockOf(item, Name));
        var beforeIndex = StartOf(index, window) - LeftOf(button, window);
        var beforeName = StartOf(name, window) - EndOf(index, window);

        RightToLeft(() =>
        {
            Settle(window);
            Assert.Equal(beforeIndex, LeftOf(button, window) + button.Bounds.Width - EndOf(index, window), 1d);
            Assert.Equal(beforeName, StartOf(index, window) - EndOf(name, window), 1d);
        });
    });

    [AvaloniaFact]
    public void GalleryItemToolTip_ReadsLeftToRight() => RightToLeft(() => WithWindow((window, _, _) =>
    {
        var tip = Assert.IsAssignableFrom<Panel>(ToolTip.GetTip((Control)new GalleryItem().Content!));
        var texts = tip.Children.OfType<TextBlock>().Where(static t => t.Name is "FileName" or "FileLocation" or "ImageSize")
            .ToDictionary(static t => t.Name!);
        window.Content = new Border { Child = tip };
        texts["FileName"].Text = "2026-12 trip";
        texts["FileLocation"].Text = NetworkPath;
        texts["ImageSize"].Text = "400 x 300";
        Settle(window);

        Assert.All(texts.Values, static text => AssertReadsLeftToRight(text.TextLayout));
        // Each starts at the right, as the labeled ones do
        var ends = texts.Values.Select(text => EndOf(text, window)).ToArray();
        Assert.InRange(ends.Max() - ends.Min(), 0, 2);
    }));

    [AvaloniaTheory]
    [InlineData("Next10")]
    [InlineData("Previous10")]
    [InlineData(ToolbarButtonIds.Next100)]
    [InlineData("Previous100")]
    [InlineData(ToolbarButtonIds.NextArchive)]
    [InlineData(ToolbarButtonIds.PreviousArchive)]
    public void ToolbarButton_SignedStep_HasItsSignFirst(string id) => RightToLeft(() =>
    {
        var button = ToolbarButtonFactory.Create(id)!;
        Show(new Border { Child = button }, _ =>
            AssertReadsLeftToRight(button.GetVisualDescendants().OfType<TextBlock>().Single().TextLayout));
    });

    [AvaloniaFact]
    public void NumberBox_NegativeNumber_HasItsSignFirstAndStartsAtTheRight() => RightToLeft(() =>
    {
        var box = new NumericUpDown { Value = -50, FormatString = "N0", Width = 120 };
        Show(new Border { Child = box }, window =>
        {
            var text = box.GetVisualDescendants().OfType<TextPresenter>().Single();
            AssertReadsLeftToRight(text.TextLayout);
            var last = text.TextLayout.HitTestTextRange(2, 1).First();
            var end = text.TranslatePoint(new Point(last.Right, 0), window)!.Value.X;
            Assert.InRange(LeftOf(box, window) + box.Bounds.Width - end, 0, 20);
        });
    });

    [AvaloniaFact]
    public void FavoriteItem_FolderAndItsPath_ReadLeftToRight() => RightToLeft(() => WithWindow((window, vm, _) =>
    {
        const string folder = "2026-12 trip";
        using var entry = new FavoritesEntryViewModel();
        entry.Initialize(NetworkPath, folder, slot: null, isCurrentItem: false, vm);
        var item = new FavoriteItem { DataContext = entry };
        window.Content = item;
        Settle(window);
        AssertReadsLeftToRight(TextBlockOf(item, folder).TextLayout);

        var tip = Assert.IsType<TextBlock>(ToolTip.GetTip(item.FindControl<TextIconButton>("MainButton")!));
        window.Content = new Border { DataContext = entry, Child = tip };
        Settle(window);
        Assert.Equal(NetworkPath, tip.Text);
        AssertReadsLeftToRight(tip.TextLayout);
    }));

    [AvaloniaFact]
    public void DeletedFile_Message_KeepsTheNameInOrder() => InHebrew(() => WithWindow((window, vm, _) =>
    {
        Settings.UIProperties.ShowRecycleConfirmation = false;
        vm.ToolTip = new ToolTipViewModel();
        window.ViewModel = vm;

        Assert.True(FileManager.DeleteFileWithOptionalDialog(true, Name, new DeletingPlatform(), window).IsCompletedSuccessfully);

        // Without the marks around it, which are invisible, the name would read "jpg.001"
        Assert.EndsWith($"\u2066{Name}\u2069", vm.ToolTip!.ToolTipMessageSource.CurrentValue, StringComparison.Ordinal);
    }));

    [AvaloniaFact]
    public void SearchResult_LeftToRightLanguage_StartsAtTheLeft() => WithWindow((window, _, _) =>
    {
        var text = ShowSearchResult(window, out var list);
        Assert.InRange(LeftOf(text, window) - LeftOf(list, window), 0, 20);
    });

    private sealed class DeletingPlatform : TestTabServices.OrdinalPlatform, IPlatformSpecificService
    {
        Task<bool> IPlatformSpecificService.DeleteFile(string path, bool recycle) => Task.FromResult(true);

        bool IPlatformSpecificService.CanMoveToRecycleBin(string path) => true;
    }

    internal static BatchResizeViewModel NewBatchResize() => new(static () => Task.FromResult(string.Empty),
        static () => Task.FromResult<IReadOnlyList<string>>([]),
        static _ => ValueTask.FromResult<IReadOnlyList<FileInfo>>([]), static _ => { },
        new BatchResizeWindowConfig.BatchResizeWindowProperties());

    private static HighlightableTextBlock ShowSearchResult(TestMainWindow window, out ItemsControl list)
    {
        var dialog = new FileSearchDialog();
        list = dialog.SearchItemsControl;
        window.Width = 800;
        window.Height = 600;
        window.Content = dialog;
        list.ItemsSource = new[] { new FileSearchItem(new FileSearchResult(new FileInfo(Name), 0, 1), null, 0) };
        Settle(window);
        return dialog.GetVisualDescendants().OfType<HighlightableTextBlock>().Single();
    }

    // Runs the test in Hebrew itself, for the texts that are put together by what language is loaded
    private static void InHebrew(Action test)
    {
        TranslationManager.LoadLanguage("he");
        try
        {
            RightToLeft(test);
        }
        finally
        {
            TranslationManager.LoadLanguage("en");
        }
    }

    private static TextLayout ShowImageInfo(TestMainWindow window, MainWindowViewModel vm, string box, string text)
    {
        var view = new ImageInfoView { DataContext = vm };
        window.Content = view;
        Settle(window);
        return Type(view.FindControl<TextBox>(box)!, text);
    }

    private static TextBlock ShowTab(TestMainWindow window, out Control tab)
    {
        var main = new MainView();
        window.Content = main;
        window.Width = 800;
        ((MainWindowViewModel)window.DataContext!).WindowTabs.CreateTab();
        Settle(window);
        tab = Assert.IsAssignableFrom<Control>(main.MainTabControl.ContainerFromIndex(0));
        return tab.GetVisualDescendants().OfType<TextBlock>().Single();
    }

    private static FileHistoryItem ShowHistoryItem(TestMainWindow window, MainWindowViewModel vm)
    {
        var entry = new FileHistoryEntryViewModel();
        entry.Initialize(Name, Name, isPinned: false, isCurrentItem: false, index: 3, vm);
        var item = new FileHistoryItem { DataContext = entry };
        window.Width = 400;
        window.Content = item;
        Settle(window);
        return item;
    }

    // The text as the box shows it
    private static TextLayout Type(TextBox box, string text)
    {
        var presenter = box.GetVisualDescendants().OfType<TextPresenter>().Single();
        presenter.Text = text;
        Dispatcher.UIThread.RunJobs();
        return presenter.TextLayout;
    }

    private static TextBlock TextBlockOf(Visual parent, string text) =>
        parent.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == text);

    // Whether the text's first character is to the left of its last, which it is not when the text is reordered
    private static void AssertReadsLeftToRight(TextLayout layout) =>
        Assert.True(XOf(layout, 0) < XOf(layout, layout.TextLines.Sum(static line => line.Length) - 1));

    private static double XOf(TextLayout layout, int index) => layout.HitTestTextRange(index, 1).First().X;

    // Where the control is across the window, from the left as it is seen
    private static double LeftOf(Control control, Visual window) => MiddleOf(control, window) - control.Bounds.Width / 2;

    // Where the text itself begins and ends across the window, from the left as it is seen
    private static double StartOf(TextBlock text, Visual window) => EdgesOf(text, window).Left;

    private static double EndOf(TextBlock text, Visual window) => EdgesOf(text, window).Right;

    private static (double Left, double Right) EdgesOf(TextBlock text, Visual window)
    {
        var characters = text.TextLayout.HitTestTextRange(0, text.Text!.Length).ToArray();
        var left = characters.Min(static c => c.Left) + text.Padding.Left;
        var right = characters.Max(static c => c.Right) + text.Padding.Left;
        return (text.TranslatePoint(new Point(left, 0), window)!.Value.X,
            text.TranslatePoint(new Point(right, 0), window)!.Value.X);
    }
}
