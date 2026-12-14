using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.Config;
using PicView.Avalonia.Views.Gallery;
using PicView.Core.Gallery;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.SettingsSearch;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Tests.Gallery;

/// <summary>
/// The places that switch the Gallery Display Mode: the gallery's two buttons and its menus, and the Settings window.
/// </summary>
[Collection("Sequential")]
public class GalleryDisplayModeSwitchingTests
{
    public GalleryDisplayModeSwitchingTests()
    {
        ObservableSystem.DefaultFrameProvider = new MockFrameProvider();
        TranslationManager.Init();
        SetDefaults();
    }

    private sealed class MockFrameProvider : FrameProvider
    {
        public override long GetFrameCount() => 0;
        public override void Register(IFrameRunnerWorkItem callback) => callback.MoveNext(0);
    }

    [AvaloniaFact]
    public void SwitchButtons_InGrid_ShowTheToTilesButtonWithTheToggleCommandAndATooltip()
    {
        WithGalleryView((core, gallery, _, view) =>
        {
            Assert.True(TranslationManager.LoadLanguage("en"));
            core.Translation.UpdateLanguage();
            var toTiles = view.FindControl<IconButton>("ToTilesButton")!;
            var toGrid = view.FindControl<IconButton>("ToGridButton")!;

            Assert.True(toTiles.IsVisible);
            Assert.False(toGrid.IsVisible);
            Assert.Same(gallery.ToggleExpandedDisplayModeCommand, toTiles.Command);
            Assert.Same(gallery.ToggleExpandedDisplayModeCommand, toGrid.Command);
            Assert.Equal("Switch gallery display mode", ToolTip.GetTip(toTiles));
            Assert.Equal("Switch gallery display mode", ToolTip.GetTip(toGrid));
        });
    }

    [AvaloniaTheory]
    [InlineData(GalleryDisplayMode.Masonry)]
    [InlineData(GalleryDisplayMode.Rows)]
    public void SwitchButtons_InMasonryOrRows_ShowTheToGridButton(GalleryDisplayMode mode)
    {
        WithGalleryView((_, gallery, _, view) =>
        {
            gallery.SetExpandedDisplayModeCommand.Execute(mode);

            Assert.False(view.FindControl<IconButton>("ToTilesButton")!.IsVisible);
            Assert.True(view.FindControl<IconButton>("ToGridButton")!.IsVisible);
        });
    }

    [AvaloniaTheory]
    [InlineData(GalleryDisplayMode.Grid, true)]
    [InlineData(GalleryDisplayMode.Masonry, false)]
    [InlineData(GalleryDisplayMode.Rows, false)]
    public void GalleryMenu_Expanded_ShowsTheExpandedStretchOnlyInGrid(GalleryDisplayMode mode, bool stretchIsShown)
    {
        WithGalleryView((_, gallery, tab, view) =>
        {
            var menu = MenuOf(view, tab);
            tab.Gallery.Switcher.ToggleExpanded();

            gallery.SetExpandedDisplayModeCommand.Execute(mode);

            Assert.True(Item(menu, "DisplayModeMenuItem").IsVisible);
            Assert.Equal(stretchIsShown, Item(menu, "ExpandedStretchMenuItem").IsVisible);
            Assert.False(Item(menu, "DockedStretchMenuItem").IsVisible);
        });
    }

    [AvaloniaFact]
    public void GalleryMenu_NotExpanded_ShowsTheDockedStretchAndNoDisplayMode()
    {
        WithGalleryView((_, gallery, tab, view) =>
        {
            var menu = MenuOf(view, tab);

            gallery.SetExpandedDisplayModeCommand.Execute(GalleryDisplayMode.Masonry);

            Assert.False(Item(menu, "DisplayModeMenuItem").IsVisible);
            Assert.False(Item(menu, "ExpandedStretchMenuItem").IsVisible);
            Assert.True(Item(menu, "DockedStretchMenuItem").IsVisible);
        });
    }

    [AvaloniaTheory]
    [InlineData("DisplayModeGridMenuItem", GalleryDisplayMode.Grid)]
    [InlineData("DisplayModeMasonryMenuItem", GalleryDisplayMode.Masonry)]
    [InlineData("DisplayModeRowsMenuItem", GalleryDisplayMode.Rows)]
    public void GalleryMenu_DisplayModeItem_SetsItsModeAndIsTheOnlyOneChecked(string itemName, GalleryDisplayMode mode)
    {
        WithGalleryView((_, gallery, tab, view) =>
        {
            var displayModes = Item(MenuOf(view, tab), "DisplayModeMenuItem");
            // Start from another mode, so Grid is a change too
            gallery.SetExpandedDisplayModeCommand.Execute(
                mode is GalleryDisplayMode.Grid ? GalleryDisplayMode.Rows : GalleryDisplayMode.Grid);
            var item = Item(displayModes, itemName);

            item.Command!.Execute(item.CommandParameter);

            // The window's, which it stores only when it closes
            Assert.Equal(mode, gallery.ExpandedGalleryDisplayMode.Value);
            Assert.Equal(GalleryDisplayMode.Grid, Settings.Gallery.ExpandedGalleryDisplayMode);
            Assert.Equal(MenuItemToggleType.Radio, item.ToggleType);
            Assert.Equal([itemName], displayModes.Items.OfType<MenuItem>().Where(x => x.IsChecked).Select(x => x.Name));
        });
    }

    // Defaults: the Docked Gallery is UniformToFill and the Expanded Gallery is Uniform
    [AvaloniaTheory]
    [InlineData("DockedStretchMenuItem", GalleryStretchMode.UniformToFill)]
    [InlineData("ExpandedStretchMenuItem", GalleryStretchMode.Uniform)]
    public void GalleryMenu_StretchCommand_ChecksOnlyTheChosenStretchItem(string menuName, GalleryStretchMode previous)
    {
        WithGalleryView((_, gallery, tab, view) =>
        {
            var stretches = Item(MenuOf(view, tab), menuName);
            var square = StretchItem(stretches, GalleryStretchMode.Square);
            var before = StretchItem(stretches, previous);
            Assert.True(before.IsChecked);
            Assert.False(square.IsChecked);

            (menuName == "DockedStretchMenuItem"
                ? gallery.SetDockedStretchModeCommand
                : gallery.SetExpandedStretchModeCommand).Execute(GalleryStretchMode.Square);

            Assert.True(square.IsChecked);
            Assert.False(before.IsChecked);
            Assert.Equal(1, stretches.Items.OfType<MenuItem>().Count(x => x.IsChecked));
        });
    }

    [AvaloniaFact]
    public void ItemMenu_HasTheThreeDisplayModesAsRadioItems()
    {
        var displayModes = Item(new GalleryItemContextMenu(), "ItemDisplayModeMenuItem")
            .Items.OfType<MenuItem>().ToList();

        Assert.Equal([GalleryDisplayMode.Grid, GalleryDisplayMode.Masonry, GalleryDisplayMode.Rows],
            displayModes.Select(x => (GalleryDisplayMode)x.CommandParameter!));
        Assert.All(displayModes, x => Assert.Equal(MenuItemToggleType.Radio, x.ToggleType));
    }

    // A context menu takes its DataContext from its control as it opens; the tests give it directly, so no popup opens
    [AvaloniaTheory]
    [InlineData(GalleryDisplayMode.Masonry)]
    [InlineData(GalleryDisplayMode.Rows)]
    public void SettingsButton_Clicked_SetsThatDisplayMode(GalleryDisplayMode expected)
    {
        WithGallerySettings((gallery, view) =>
        {
            Click(DisplayModeButton(view, expected));

            Assert.Equal(expected, gallery.ExpandedGalleryDisplayMode.Value);
            Assert.Equal(expected is GalleryDisplayMode.Rows, gallery.RowsWasLastUsedDisplayMode);
            Assert.Equal(GalleryDisplayMode.Grid, Settings.Gallery.ExpandedGalleryDisplayMode);
        });
    }

    [AvaloniaFact]
    public void SettingsButton_GridAfterRows_SetsGridAndStillRemembersRows()
    {
        WithGallerySettings((gallery, view) =>
        {
            Click(DisplayModeButton(view, GalleryDisplayMode.Rows));

            Click(DisplayModeButton(view, GalleryDisplayMode.Grid));

            Assert.Equal(GalleryDisplayMode.Grid, gallery.ExpandedGalleryDisplayMode.Value);
            Assert.True(gallery.RowsWasLastUsedDisplayMode);
            Assert.False(Settings.Gallery.RowsWasLastUsedDisplayMode);
        });
    }

    [AvaloniaTheory]
    [InlineData(GalleryDisplayMode.Grid)]
    [InlineData(GalleryDisplayMode.Masonry)]
    [InlineData(GalleryDisplayMode.Rows)]
    public void SettingsButtons_CommandSetsDisplayMode_MarksItsButtonCurrent(GalleryDisplayMode mode)
    {
        WithGallerySettings((gallery, view) =>
        {
            // Another mode first, so the buttons have to follow the command
            gallery.SetExpandedDisplayModeCommand.Execute(mode is GalleryDisplayMode.Grid
                ? GalleryDisplayMode.Masonry
                : GalleryDisplayMode.Grid);
            gallery.SetExpandedDisplayModeCommand.Execute(mode);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal([mode], CurrentDisplayModes(view));
        });
    }

    [AvaloniaFact]
    public void SettingsButtons_ToggleCommandFromGrid_MarksMasonryCurrent()
    {
        WithGallerySettings((gallery, view) =>
        {
            gallery.ToggleExpandedDisplayModeCommand.Execute(Unit.Default);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal([GalleryDisplayMode.Masonry], CurrentDisplayModes(view));
        });
    }

    // Showing the settings marks the saved mode's button current. In every saved state that must write nothing: no new
    // value, no change to which of Masonry and Rows was used last, no save
    [AvaloniaTheory]
    [InlineData(GalleryDisplayMode.Grid, true)]
    [InlineData(GalleryDisplayMode.Grid, false)]
    [InlineData(GalleryDisplayMode.Masonry, false)]
    [InlineData(GalleryDisplayMode.Rows, true)]
    // A file edited by hand, where the last used mode disagrees with the saved one, is left as it is too
    [InlineData(GalleryDisplayMode.Masonry, true)]
    [InlineData(GalleryDisplayMode.Rows, false)]
    public void SettingsButtons_Shown_MarkTheSavedModeAndWriteNothing(GalleryDisplayMode saved, bool rowsWasLastUsed)
    {
        Settings.Gallery.ExpandedGalleryDisplayMode = saved;
        Settings.Gallery.RowsWasLastUsedDisplayMode = rowsWasLastUsed;
        // As WithGallerySettings, with the setting watched from before the view exists
        var saves = 0;
        var core = NewCore(() =>
        {
            saves++;
            return ValueTask.FromResult(true);
        });
        core.GallerySettings.Start();
        var gallery = ActiveWindowGallery(core);
        var idle = core.GallerySettings.Saving;
        var published = 0;
        using var subscription = gallery.ExpandedGalleryDisplayMode.Skip(1).Subscribe(_ => published++);
        var view = new GallerySettingsView();
        var window = new Window { DataContext = core, Content = view };

        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();

            Assert.Equal([saved], CurrentDisplayModes(view));
            // The setting publishes no new value, and nothing writes the record or saves
            Assert.Equal(0, published);
            // The save was not called. It ends at once here, which can leave the idle task in place even after a
            // save, so the count is what tells
            Assert.Equal(0, saves);
            Assert.Same(idle, core.GallerySettings.Saving);
            Assert.Equal(saved, gallery.ExpandedGalleryDisplayMode.Value);
            Assert.Equal(rowsWasLastUsed, gallery.RowsWasLastUsedDisplayMode);
            Assert.Equal(saved, Settings.Gallery.ExpandedGalleryDisplayMode);
            Assert.Equal(rowsWasLastUsed, Settings.Gallery.RowsWasLastUsedDisplayMode);
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public void SettingsSearch_GalleryDisplayMode_IsSuggestedAndFoundByItsModes()
    {
        Assert.True(TranslationManager.LoadLanguage("en"));

        var item = Assert.Single(SettingsSearchIndex.Build(), x => x.Key == SettingKey.GalleryDisplayMode);

        Assert.Equal("Gallery display mode", item.Name);
        Assert.Contains("Grid", item.Keywords);
        Assert.Contains("Masonry", item.Keywords);
        Assert.Contains("Rows", item.Keywords);
    }

    // The shared gallery settings save through the delegate, so no test here writes the settings file
    private static CoreViewModel NewCore(Func<ValueTask<bool>>? save = null) =>
        new(null, _ => new ImageModel(),
            saveGallerySettings: save ?? (static () => ValueTask.FromResult(true)));

    // The Settings window edits the Active Main Window, here the only one, whose gallery settings are given
    private static Button DisplayModeButton(GallerySettingsView view, GalleryDisplayMode mode) =>
        view.FindControl<Button>($"DisplayMode{mode}Button")!;

    private static GalleryDisplayMode[] CurrentDisplayModes(GallerySettingsView view) =>
        new[] { GalleryDisplayMode.Grid, GalleryDisplayMode.Masonry, GalleryDisplayMode.Rows }
            .Where(mode => DisplayModeButton(view, mode).Classes.Contains("current")).ToArray();

    // As a click does: the button's command runs only while the button is enabled
    private static void Click(Button button)
    {
        if (button.IsEffectivelyEnabled && button.Command is { } command && command.CanExecute(button.CommandParameter))
        {
            command.Execute(button.CommandParameter);
        }

        Dispatcher.UIThread.RunJobs();
    }

    private static void WithGallerySettings(Action<WindowGallerySettings, GallerySettingsView> test)
    {
        var core = NewCore();
        core.GallerySettings.Start();
        var gallery = ActiveWindowGallery(core);
        var view = new GallerySettingsView();
        var window = new Window { DataContext = core, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            test(gallery, view);
        }
        finally
        {
            window.Close();
        }
    }

    // A Main Window made active, with its gallery settings started as an opened window's are
    private static WindowGallerySettings ActiveWindowGallery(CoreViewModel core)
    {
        var vm = new MainWindowViewModel(core, core.Translation, core.GlobalSettings!, core.GallerySettings);
        vm.WindowSettings.Gallery.Start();
        core.MainWindows.MainWindows.Add(vm);
        core.MainWindows.ActiveWindow.Value = vm;
        return vm.WindowSettings.Gallery;
    }

    private static ContextMenu MenuOf(GalleryView view, TabViewModel tab)
    {
        var menu = ((Panel)view.Content!).ContextMenu!;
        menu.DataContext = tab;
        return menu;
    }

    private static MenuItem Item(ItemsControl parent, string name) =>
        parent.Items.OfType<MenuItem>().Single(x => x.Name == name);

    private static MenuItem StretchItem(ItemsControl parent, GalleryStretchMode mode) =>
        parent.Items.OfType<MenuItem>().Single(x => Equals(x.CommandParameter, mode));

    // The gallery view loads its XAML only when the application's DataContext is a CoreViewModel
    private static void WithGalleryView(Action<CoreViewModel, WindowGallerySettings, TabViewModel, GalleryView> test)
    {
        var core = NewCore();
        core.GallerySettings.Start();
        var vm = new MainWindowViewModel(core, core.Translation, core.GlobalSettings!, core.GallerySettings);
        vm.WindowSettings.Gallery.Start();
        var tab = vm.WindowTabs.ActiveTab.Value;
        var application = Application.Current!;
        var previous = application.DataContext;
        application.DataContext = core;
        try
        {
            test(core, vm.WindowSettings.Gallery, tab, new GalleryView { DataContext = tab });
        }
        finally
        {
            application.DataContext = previous;
        }
    }
}
