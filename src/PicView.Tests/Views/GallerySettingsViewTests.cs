using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.Config;
using PicView.Core.Gallery;
using PicView.Core.Models;
using PicView.Core.ViewModels;
using PicView.Tests.Config;
using R3;
using GalleryDockedStretchPreview = PicView.Avalonia.Views.UC.Previews.GalleryDockedStretchPreview;
using GalleryDockPreview = PicView.Avalonia.Views.UC.Previews.GalleryDockPreview;
using GalleryGridPreview = PicView.Avalonia.Views.UC.Previews.GalleryGridPreview;
using GalleryGridStretchPreview = PicView.Avalonia.Views.UC.Previews.GalleryGridStretchPreview;
using GalleryMasonryPreview = PicView.Avalonia.Views.UC.Previews.GalleryMasonryPreview;
using GalleryRowsPreview = PicView.Avalonia.Views.UC.Previews.GalleryRowsPreview;

namespace PicView.Tests.Views;

/// <summary>
/// The Settings window's gallery page shows and edits the Active Main Window's gallery look, and follows when another
/// Main Window becomes active. Auto-hide, item spacing, line spacing, mouse behavior and motion photo badges stay
/// shared.
/// </summary>
[Collection("Sequential")]
public class GallerySettingsViewTests
{
    public GallerySettingsViewTests()
    {
        SetDefaults();
    }

    private sealed class Page
    {
        public required CoreViewModel Core { get; init; }
        public required MainWindowViewModel A { get; init; }
        public required MainWindowViewModel B { get; init; }
        public required GallerySettingsView View { get; init; }
        public required Window Window { get; init; }

        // Saves of the shared gallery settings and of the global settings
        public required Func<int> Saves { get; init; }

        // Executions of either window's look commands
        public required Func<int> Commands { get; init; }

        public Button DockedStretchButton(GalleryStretchMode stretch) =>
            View.FindControl<Button>($"DockedStretch{stretch}Button")!;
        public Button GridStretchButton(GalleryStretchMode stretch) =>
            View.FindControl<Button>($"GridStretch{stretch}Button")!;
        public Button DisplayModeButton(GalleryDisplayMode mode) =>
            View.FindControl<Button>($"DisplayMode{mode}Button")!;
        public CustomSlider DockedSize => View.FindControl<CustomSlider>("DockedGallerySlider")!;
        public CustomSlider ExpandedSize => View.FindControl<CustomSlider>("ExpandedGallerySlider")!;
        public Button DockButton(string side) => View.FindControl<Button>($"Show{side}DockedGalleryButton")!;

        public void Activate(MainWindowViewModel? window)
        {
            Core.MainWindows.ActiveWindow.Value = window;
            Dispatcher.UIThread.RunJobs();
        }
    }

    // Two Main Windows with their own gallery look, the first one active, and the page shown
    private static Page Show()
    {
        var saves = 0;
        Func<ValueTask<bool>> save = () =>
        {
            saves++;
            return ValueTask.FromResult(true);
        };
        var core = new CoreViewModel(null, _ => new ImageModel(), GlobalSettingsAccess.Active(StartedSettings.New(save)),
            save);
        core.GallerySettings.Start();
        var a = NewWindow(core);
        var b = NewWindow(core);
        SetLook(a.WindowSettings.Gallery, GalleryStretchMode.Uniform, GalleryStretchMode.Square,
            GalleryDisplayMode.Grid, 80, 200);
        // A size between two ticks, which a snap to the tick would round
        SetLook(b.WindowSettings.Gallery, GalleryStretchMode.FillSquare, GalleryStretchMode.UniformToFill,
            GalleryDisplayMode.Rows, 100.5, 120.5);
        core.MainWindows.ActiveWindow.Value = a;

        var commands = 0;
        foreach (var gallery in new[] { a.WindowSettings.Gallery, b.WindowSettings.Gallery })
        {
            gallery.SetDockedStretchModeCommand.Subscribe(_ => commands++);
            gallery.SetExpandedStretchModeCommand.Subscribe(_ => commands++);
            gallery.SetExpandedDisplayModeCommand.Subscribe(_ => commands++);
        }

        var view = new GallerySettingsView();
        var window = new Window { Width = 900, Height = 2000, DataContext = core, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return new Page
        {
            Core = core, A = a, B = b, View = view, Window = window, Saves = () => saves, Commands = () => commands
        };
    }

    // A Main Window with its gallery settings started, as an opened window's are
    private static MainWindowViewModel NewWindow(CoreViewModel core)
    {
        var vm = new MainWindowViewModel(core, core.Translation, core.AppSettings, core.GallerySettings);
        vm.WindowSettings.Gallery.Start();
        core.MainWindows.MainWindows.Add(vm);
        return vm;
    }

    private static void SetLook(WindowGallerySettings gallery, GalleryStretchMode docked, GalleryStretchMode expanded,
        GalleryDisplayMode displayMode, double dockedSize, double expandedSize)
    {
        gallery.DockedGalleryStretchMode.Value = docked;
        gallery.ExpandedGalleryStretchMode.Value = expanded;
        gallery.ExpandedGalleryDisplayMode.Value = displayMode;
        gallery.DockedGalleryItemSize.Value = dockedSize;
        gallery.ExpandedGalleryItemSize.Value = expandedSize;
    }

    private static (GalleryStretchMode, GalleryStretchMode, GalleryDisplayMode, double, double) LookOf(
        MainWindowViewModel window)
    {
        var gallery = window.WindowSettings.Gallery;
        return (gallery.DockedGalleryStretchMode.Value, gallery.ExpandedGalleryStretchMode.Value,
            gallery.ExpandedGalleryDisplayMode.Value, gallery.DockedGalleryItemSize.Value,
            gallery.ExpandedGalleryItemSize.Value);
    }

    private static (GalleryStretchMode, GalleryStretchMode, GalleryDisplayMode, double, double) RecordLook()
    {
        var record = Settings.Gallery;
        return (record.DockedGalleryStretchMode, record.ExpandedGalleryStretchMode, record.ExpandedGalleryDisplayMode,
            record.DockedGalleryItemSize, record.ExpandedGalleryItemSize);
    }

    private static readonly GalleryDisplayMode[] DisplayModes =
        [GalleryDisplayMode.Grid, GalleryDisplayMode.Masonry, GalleryDisplayMode.Rows];

    private static readonly GalleryStretchMode[] GridStretches =
    [
        GalleryStretchMode.Uniform, GalleryStretchMode.UniformToFill, GalleryStretchMode.Square,
        GalleryStretchMode.FillSquare
    ];

    // The Grid thumbnail stretch buttons marked current
    private static GalleryStretchMode[] CurrentGridStretches(Page page) =>
        GridStretches.Where(stretch => page.GridStretchButton(stretch).Classes.Contains("current")).ToArray();

    // The docked thumbnail stretch buttons marked current
    private static GalleryStretchMode[] CurrentDockedStretches(Page page) =>
        GridStretches.Where(stretch => page.DockedStretchButton(stretch).Classes.Contains("current")).ToArray();

    // The display mode buttons marked current
    private static GalleryDisplayMode[] CurrentDisplayModes(Page page) =>
        DisplayModes.Where(mode => page.DisplayModeButton(mode).Classes.Contains("current")).ToArray();

    // As a click does: the button's command runs only while the button is enabled
    private static void Click(Button button)
    {
        if (button.IsEffectivelyEnabled && button.Command is { } command && command.CanExecute(button.CommandParameter))
        {
            command.Execute(button.CommandParameter);
        }

        Dispatcher.UIThread.RunJobs();
    }

    private static void AssertShows(Page page, MainWindowViewModel window)
    {
        var (docked, expanded, displayMode, dockedSize, expandedSize) = LookOf(window);
        Assert.Equal([docked], CurrentDockedStretches(page));
        Assert.Equal([expanded], CurrentGridStretches(page));
        Assert.Equal([displayMode], CurrentDisplayModes(page));
        Assert.Equal(dockedSize, page.DockedSize.Value);
        Assert.Equal(expandedSize, page.ExpandedSize.Value);
    }

    [AvaloniaFact]
    public void Page_ShowsTheActiveMainWindowsGalleryValues_AndFollowsASwitch()
    {
        var page = Show();
        try
        {
            AssertShows(page, page.A);

            page.Activate(page.B);
            AssertShows(page, page.B);

            page.Activate(page.A);
            AssertShows(page, page.A);

            // A change made elsewhere in the active window shows too
            page.A.WindowSettings.Gallery.SetDockedStretchModeCommand.Execute(GalleryStretchMode.UniformToFill);
            Dispatcher.UIThread.RunJobs();
            AssertShows(page, page.A);
        }
        finally
        {
            page.Window.Close();
        }
    }

    [AvaloniaFact]
    public void Page_ActiveMainWindowsStretchHasNoButton_MarksNothing_AndIssuesNoCommand()
    {
        var page = Show();
        try
        {
            // A number of a removed stretch mode, as an old settings file can hold
            var removed = (GalleryStretchMode)2;
            page.B.WindowSettings.Gallery.DockedGalleryStretchMode.Value = removed;

            page.Activate(page.B);

            Assert.Empty(CurrentDockedStretches(page));
            Assert.Equal(0, page.Commands());
            Assert.Equal(removed, page.B.WindowSettings.Gallery.DockedGalleryStretchMode.Value);
        }
        finally
        {
            page.Window.Close();
        }
    }

    [AvaloniaFact]
    public void Page_SwitchingTheActiveMainWindow_IssuesNoCommand_AndWritesNothing()
    {
        var page = Show();
        try
        {
            var a = LookOf(page.A);
            var b = LookOf(page.B);
            var record = RecordLook();
            var published = 0;
            using var watch = Observable.Merge(page.A.WindowSettings.Gallery.Look, page.B.WindowSettings.Gallery.Look)
                .Skip(2)
                .Subscribe(_ => published++);

            page.Activate(page.B);
            page.Activate(page.A);
            page.Activate(null);
            page.Activate(page.B);

            AssertShows(page, page.B);
            Assert.Equal(0, page.Commands());
            Assert.Equal(0, published);
            Assert.Equal(a, LookOf(page.A));
            Assert.Equal(b, LookOf(page.B));
            Assert.Equal(record, RecordLook());
            Assert.Equal(0, page.Saves());
        }
        finally
        {
            page.Window.Close();
        }
    }

    [AvaloniaFact]
    public void Page_AChange_EditsOnlyTheActiveMainWindow()
    {
        var page = Show();
        try
        {
            var a = LookOf(page.A);
            var record = RecordLook();
            page.Activate(page.B);

            // The first window's values, which the page must not still be showing
            Click(page.DockedStretchButton(GalleryStretchMode.Uniform));
            // Grid first: the Grid thumbnail stretch is disabled in the other display modes
            Click(page.DisplayModeButton(GalleryDisplayMode.Grid));
            Click(page.GridStretchButton(GalleryStretchMode.Square));

            Assert.Equal(GalleryStretchMode.Uniform, page.B.WindowSettings.Gallery.DockedGalleryStretchMode.Value);
            Assert.Equal(GalleryStretchMode.Square, page.B.WindowSettings.Gallery.ExpandedGalleryStretchMode.Value);
            Assert.Equal(GalleryDisplayMode.Grid, page.B.WindowSettings.Gallery.ExpandedGalleryDisplayMode.Value);
            Assert.Equal(3, page.Commands());
            Assert.Equal(a, LookOf(page.A));
            Assert.Equal(record, RecordLook());
            Assert.Equal(0, page.Saves());
        }
        finally
        {
            page.Window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Page_ItemSizeSlider_WritesTheActiveWindow_AndSavesNothing()
    {
        var page = Show();
        try
        {
            var a = LookOf(page.A);
            var record = RecordLook();
            page.Activate(page.B);

            page.DockedSize.Value = 130;
            page.ExpandedSize.Value = 230;
            Dispatcher.UIThread.RunJobs();
            await page.Core.SettingsSave.Saving;

            Assert.Equal(130, page.B.WindowSettings.Gallery.DockedGalleryItemSize.Value);
            Assert.Equal(230, page.B.WindowSettings.Gallery.ExpandedGalleryItemSize.Value);
            Assert.Equal(a, LookOf(page.A));
            Assert.Equal(record, RecordLook());
            Assert.Equal(0, page.Saves());
            Assert.Equal(0, page.Commands());
        }
        finally
        {
            page.Window.Close();
        }
    }

    [AvaloniaFact]
    public void Page_NoActiveMainWindow_DoesNothing()
    {
        var page = Show();
        try
        {
            var a = LookOf(page.A);
            var b = LookOf(page.B);
            var record = RecordLook();
            page.Activate(null);

            var exception = Record.Exception(() =>
            {
                Click(page.DockedStretchButton(GalleryStretchMode.Square));
                Click(page.GridStretchButton(GalleryStretchMode.FillSquare));
                Click(page.DisplayModeButton(GalleryDisplayMode.Masonry));
                page.DockedSize.Value = 140;
                page.ExpandedSize.Value = 240;
                Dispatcher.UIThread.RunJobs();
            });

            Assert.Null(exception);
            Assert.Equal(0, page.Commands());
            Assert.Equal(a, LookOf(page.A));
            Assert.Equal(b, LookOf(page.B));
            Assert.Equal(record, RecordLook());
            Assert.Equal(0, page.Saves());
        }
        finally
        {
            page.Window.Close();
        }
    }

    [AvaloniaFact]
    public void AutoHideDockedGallery_WhileClosed_ChangesTheSharedPreferenceWithoutDocking()
    {
        var page = Show();
        try
        {
            var toggle = page.View.FindControl<TextToggleButton>("AutoHideDockedGalleryToggleButton")!;
            Assert.True(toggle.IsEffectivelyEnabled);
            Assert.False(toggle.IsChecked);
            toggle.IsChecked = true;
            page.Activate(page.B);

            Assert.True(toggle.IsChecked);
            Assert.True(page.A.GallerySettings.AutoHideDockedGallery.Value);
            Assert.True(page.B.GallerySettings.AutoHideDockedGallery.Value);
            Assert.True(Settings.Gallery.AutoHideDockedGallery);
            Assert.False(page.A.WindowTabs.ActiveTab.Value.Gallery.IsDocked.Value);
            Assert.False(page.B.WindowTabs.ActiveTab.Value.Gallery.IsDocked.Value);
            Assert.Equal(1, page.Saves());
        }
        finally
        {
            page.Window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Page_TheStayingSettings_StillWriteThroughAndSave()
    {
        var page = Show();
        try
        {
            var a = LookOf(page.A);
            var b = LookOf(page.B);
            var spacing = page.View.FindControl<CustomSlider>("ItemSpacingSlider")!;
            var lineSpacing = page.View.FindControl<CustomSlider>("LineSpacingSlider")!;
            var badges = page.View.FindControl<TextToggleButton>("MotionPhotoBadgesToggleButton")!;
            var newSpacing = Settings.Gallery.ItemSpacing + 3;
            var newLineSpacing = Settings.Gallery.LineSpacing + 2;
            var showBadges = !Settings.Gallery.ShowMotionPhotoBadges;

            spacing.Value = newSpacing;
            lineSpacing.Value = newLineSpacing;
            badges.IsChecked = showBadges;
            Dispatcher.UIThread.RunJobs();
            await page.Core.SettingsSave.Saving;

            Assert.Equal(newSpacing, page.Core.GallerySettings.GalleryItemSpacing.Value);
            Assert.Equal(newSpacing, Settings.Gallery.ItemSpacing);
            Assert.Equal(newLineSpacing, page.Core.GallerySettings.GalleryLineSpacing.Value);
            Assert.Equal(newLineSpacing, Settings.Gallery.LineSpacing);
            Assert.Equal(showBadges, page.Core.GallerySettings.ShowMotionPhotoBadges.Value);
            Assert.Equal(showBadges, Settings.Gallery.ShowMotionPhotoBadges);
            Assert.InRange(page.Saves(), 1, 3);
            Assert.Equal(a, LookOf(page.A));
            Assert.Equal(b, LookOf(page.B));
        }
        finally
        {
            page.Window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Page_MouseBehavior_IsShownWrittenAndSaved()
    {
        var page = Show();
        try
        {
            var comboBox = page.View.FindControl<ComboBox>("GalleryMouseBehaviorComboBox")!;
            Assert.Equal(3, comboBox.ItemCount);
            Assert.Equal(0, comboBox.SelectedIndex);

            comboBox.SelectedIndex = 2;
            Dispatcher.UIThread.RunJobs();
            await page.Core.SettingsSave.Saving;

            Assert.Equal(GalleryMouseBehavior.DragToScroll, Settings.Gallery.GalleryMouseBehavior);
            Assert.Equal(1, page.Saves());

            page.Core.GallerySettings.GalleryMouseBehaviorIndex.Value = 1;
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(1, comboBox.SelectedIndex);
        }
        finally
        {
            page.Window.Close();
        }
    }

    [AvaloniaFact]
    public void Page_ActiveMainWindowClosesUnderIt_FollowsTheRemainingWindow()
    {
        var page = Show();
        try
        {
            var b = LookOf(page.B);
            var record = RecordLook();

            // As a close does: the window's settings are disposed, then the remaining window becomes active
            var exception = Record.Exception(() =>
            {
                page.A.WindowSettings.Dispose();
                Dispatcher.UIThread.RunJobs();
                page.Core.MainWindows.MainWindows.Remove(page.A);
                page.Activate(page.B);
            });

            Assert.Null(exception);
            AssertShows(page, page.B);
            Assert.Equal(0, page.Commands());
            Assert.Equal(b, LookOf(page.B));

            Click(page.DisplayModeButton(GalleryDisplayMode.Masonry));
            Assert.Equal(GalleryDisplayMode.Masonry, page.B.WindowSettings.Gallery.ExpandedGalleryDisplayMode.Value);
            Assert.Equal(1, page.Commands());
            Assert.Equal(record, RecordLook());
            Assert.Equal(0, page.Saves());
        }
        finally
        {
            page.Window.Close();
        }
    }

    private static readonly string[] Sides = ["Bottom", "Top", "Right", "Left"];

    // As the gallery view model does once the docked gallery shows at that edge of the active tab
    private static void ShowDockedAt(MainWindowViewModel window, GalleryDockPosition position)
    {
        var gallery = window.WindowTabs.ActiveTab.Value.Gallery;
        gallery.Initialize(window.GallerySettings);
        window.WindowSettings.Gallery.DockPosition.Value = position;
        gallery.Switcher.Start(docked: true);
        Dispatcher.UIThread.RunJobs();
    }

    // The buttons of the current dock position: marked current, and disabled, as docking there again does nothing
    private static string[] CurrentSides(Page page) =>
        Sides.Where(side => page.DockButton(side).Classes.Contains("current")).ToArray();

    private static string[] DisabledSides(Page page) =>
        Sides.Where(side => !page.DockButton(side).IsEffectivelyEnabled).ToArray();

    [AvaloniaFact]
    public void DockButtons_EachShowAPreviewOfTheirPosition()
    {
        var page = Show();
        try
        {
            foreach (var (side, position) in new[]
                     {
                         ("Bottom", GalleryDockPosition.Bottom), ("Top", GalleryDockPosition.Top),
                         ("Right", GalleryDockPosition.Right), ("Left", GalleryDockPosition.Left)
                     })
            {
                var preview = page.DockButton(side).GetVisualDescendants().OfType<GalleryDockPreview>().Single();
                Assert.Equal(position, preview.Position);
            }
        }
        finally
        {
            page.Window.Close();
        }
    }

    [AvaloniaFact]
    public void CurrentDockPosition_IsTheOnlyOneMarkedCurrent_AndDisabled()
    {
        var page = Show();
        try
        {
            ShowDockedAt(page.A, GalleryDockPosition.Bottom);
            Assert.Equal(["Bottom"], CurrentSides(page));
            Assert.Equal(["Bottom"], DisabledSides(page));
        }
        finally
        {
            page.Window.Close();
        }
    }

    [AvaloniaFact]
    public void ClickingLeftPreview_DocksLeft()
    {
        var page = Show();
        try
        {
            ShowDockedAt(page.A, GalleryDockPosition.Bottom);
            var gallery = page.A.WindowTabs.ActiveTab.Value.Gallery;
            GalleryDockPosition? docked = null;
            gallery.DockAtCommand.Subscribe(position => docked = position);

            // On the preview in the middle of the button, which must not take the click from it
            var left = page.DockButton("Left");
            Assert.True(left.IsEffectivelyEnabled);
            var center = left.TranslatePoint(new Point(left.Bounds.Width / 2, left.Bounds.Height / 2), page.Window)!.Value;
            page.Window.MouseDown(center, MouseButton.Left);
            page.Window.MouseUp(center, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(GalleryDockPosition.Left, docked);
        }
        finally
        {
            page.Window.Close();
        }
    }

    [AvaloniaFact]
    public void ActiveWindowChange_MovesTheCurrentPosition()
    {
        var page = Show();
        try
        {
            ShowDockedAt(page.A, GalleryDockPosition.Bottom);
            ShowDockedAt(page.B, GalleryDockPosition.Top);

            page.Activate(page.B);

            Assert.Equal(["Top"], CurrentSides(page));
            Assert.Equal(["Top"], DisabledSides(page));
        }
        finally
        {
            page.Window.Close();
        }
    }

    [AvaloniaFact]
    public void NoActiveWindow_NoButtonIsMarkedCurrent()
    {
        var page = Show();
        try
        {
            ShowDockedAt(page.A, GalleryDockPosition.Bottom);

            page.Activate(null);

            // Every button is disabled, as their command has nothing to run, yet none is the current one
            Assert.Empty(CurrentSides(page));
        }
        finally
        {
            page.Window.Close();
        }
    }

    [AvaloniaFact]
    public void DisplayModeButtons_EachShowAPreviewOfTheirMode()
    {
        var page = Show();
        try
        {
            Assert.Single(page.DisplayModeButton(GalleryDisplayMode.Grid).GetVisualDescendants()
                .OfType<GalleryGridPreview>());
            Assert.Single(page.DisplayModeButton(GalleryDisplayMode.Masonry).GetVisualDescendants()
                .OfType<GalleryMasonryPreview>());
            Assert.Single(page.DisplayModeButton(GalleryDisplayMode.Rows).GetVisualDescendants()
                .OfType<GalleryRowsPreview>());
            Assert.All(DisplayModes, mode => Assert.NotNull(page.DisplayModeButton(mode).GetVisualDescendants()
                .OfType<GalleryLayoutPreview>().Single().Icon));
        }
        finally
        {
            page.Window.Close();
        }
    }

    [AvaloniaFact]
    public void CurrentDisplayMode_IsTheOnlyOneMarkedCurrent_AndDisabled()
    {
        var page = Show();
        try
        {
            Assert.Equal([GalleryDisplayMode.Grid], CurrentDisplayModes(page));
            Assert.Equal([GalleryDisplayMode.Grid],
                DisplayModes.Where(mode => !page.DisplayModeButton(mode).IsEnabled).ToArray());

            page.Activate(page.B);

            Assert.Equal([GalleryDisplayMode.Rows], CurrentDisplayModes(page));
            Assert.Equal([GalleryDisplayMode.Rows],
                DisplayModes.Where(mode => !page.DisplayModeButton(mode).IsEnabled).ToArray());
        }
        finally
        {
            page.Window.Close();
        }
    }

    [AvaloniaFact]
    public void ClickingTheCurrentDisplayMode_RunsNoCommand()
    {
        var page = Show();
        try
        {
            Click(page.DisplayModeButton(GalleryDisplayMode.Grid));

            Assert.Equal(0, page.Commands());
        }
        finally
        {
            page.Window.Close();
        }
    }

    [AvaloniaFact]
    public void DockedStretchButtons_EachShowAOneRowPreviewOfTheirStretch()
    {
        var page = Show();
        try
        {
            Assert.All(GridStretches, stretch => Assert.Equal(stretch,
                page.DockedStretchButton(stretch).GetVisualDescendants().OfType<GalleryDockedStretchPreview>().Single()
                    .StretchMode));
        }
        finally
        {
            page.Window.Close();
        }
    }

    [AvaloniaFact]
    public void CurrentDockedStretch_IsTheOnlyOneMarkedCurrent_AndDisabled_AndFollowsTheWindow()
    {
        var page = Show();
        try
        {
            Assert.Equal([GalleryStretchMode.Uniform], CurrentDockedStretches(page));
            Assert.Equal([GalleryStretchMode.Uniform],
                GridStretches.Where(stretch => !page.DockedStretchButton(stretch).IsEffectivelyEnabled).ToArray());

            page.Activate(page.B);

            Assert.Equal([GalleryStretchMode.FillSquare], CurrentDockedStretches(page));
        }
        finally
        {
            page.Window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(GalleryStretchMode.UniformToFill)]
    [InlineData(GalleryStretchMode.Square)]
    [InlineData(GalleryStretchMode.FillSquare)]
    public void ClickingADockedStretchButton_SetsThatStretchOnTheActiveWindow(GalleryStretchMode stretch)
    {
        var page = Show();
        try
        {
            var record = RecordLook();

            Click(page.DockedStretchButton(stretch));

            Assert.Equal(stretch, page.A.WindowSettings.Gallery.DockedGalleryStretchMode.Value);
            Assert.Equal([stretch], CurrentDockedStretches(page));
            Assert.Equal(1, page.Commands());
            // The Active Main Window's, which it stores only when it closes
            Assert.Equal(record, RecordLook());
        }
        finally
        {
            page.Window.Close();
        }
    }

    [AvaloniaFact]
    public void GridStretchButtons_EachShowAPreviewOfTheirStretch()
    {
        var page = Show();
        try
        {
            Assert.All(GridStretches, stretch => Assert.Equal(stretch,
                page.GridStretchButton(stretch).GetVisualDescendants().OfType<GalleryGridStretchPreview>().Single().StretchMode));
        }
        finally
        {
            page.Window.Close();
        }
    }

    [AvaloniaFact]
    public void CurrentGridStretch_IsTheOnlyOneMarkedCurrent_AndDisabled()
    {
        var page = Show();
        try
        {
            Assert.Equal([GalleryStretchMode.Square], CurrentGridStretches(page));
            Assert.Equal([GalleryStretchMode.Square],
                GridStretches.Where(stretch => !page.GridStretchButton(stretch).IsEffectivelyEnabled).ToArray());

            page.A.WindowSettings.Gallery.SetExpandedStretchModeCommand.Execute(GalleryStretchMode.Uniform);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal([GalleryStretchMode.Uniform], CurrentGridStretches(page));
        }
        finally
        {
            page.Window.Close();
        }
    }

    [AvaloniaFact]
    public void GridStretchButtons_OutsideGrid_AreAllDisabled_AndStillMarkTheCurrentOne()
    {
        var page = Show();
        try
        {
            // The second window shows Rows, where the Grid thumbnail stretch does nothing
            page.Activate(page.B);

            Assert.Equal([GalleryStretchMode.UniformToFill], CurrentGridStretches(page));
            Assert.All(GridStretches, stretch => Assert.False(page.GridStretchButton(stretch).IsEffectivelyEnabled));

            Click(page.GridStretchButton(GalleryStretchMode.Uniform));
            Assert.Equal(0, page.Commands());
        }
        finally
        {
            page.Window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(GalleryStretchMode.Uniform)]
    [InlineData(GalleryStretchMode.UniformToFill)]
    [InlineData(GalleryStretchMode.FillSquare)]
    public void ClickingAGridStretchButton_SetsThatStretchOnTheActiveWindow(GalleryStretchMode stretch)
    {
        var page = Show();
        try
        {
            var record = RecordLook();

            Click(page.GridStretchButton(stretch));

            Assert.Equal(stretch, page.A.WindowSettings.Gallery.ExpandedGalleryStretchMode.Value);
            Assert.Equal([stretch], CurrentGridStretches(page));
            Assert.Equal(1, page.Commands());
            // The Active Main Window's, which it stores only when it closes
            Assert.Equal(record, RecordLook());
        }
        finally
        {
            page.Window.Close();
        }
    }

    // The names of the preview buttons that show a checkmark
    private static string[] CheckedButtons(Page page)
    {
        var checkmark = page.View.FindResource("CheckmarkImage");
        Assert.NotNull(checkmark);
        return page.View.GetVisualDescendants().OfType<Button>()
            .Where(button => button.Classes.Contains("galleryDockButton") && button.GetVisualDescendants()
                .OfType<Image>().Single(image => ReferenceEquals(image.Source, checkmark)).IsVisible)
            .Select(static button => button.Name!)
            .ToArray();
    }

    [AvaloniaFact]
    public void Checkmarks_ShowOnTheCurrentChoicesOnly_AndFollowTheActiveWindow()
    {
        var page = Show();
        try
        {
            // The gallery is not docked, so no dock position is current
            Assert.Equal(["DisplayModeGridButton", "GridStretchSquareButton", "DockedStretchUniformButton"],
                CheckedButtons(page));

            ShowDockedAt(page.A, GalleryDockPosition.Left);
            Click(page.DisplayModeButton(GalleryDisplayMode.Masonry));
            Click(page.DockedStretchButton(GalleryStretchMode.Square));
            Assert.Equal(
            [
                "ShowLeftDockedGalleryButton", "DisplayModeMasonryButton", "GridStretchSquareButton",
                "DockedStretchSquareButton"
            ], CheckedButtons(page));

            page.Activate(page.B);
            Assert.Equal(["DisplayModeRowsButton", "GridStretchUniformToFillButton", "DockedStretchFillSquareButton"],
                CheckedButtons(page));

            page.Activate(null);
            Assert.Empty(CheckedButtons(page));
        }
        finally
        {
            page.Window.Close();
        }
    }

    // A brush that shows: a solid color that is not fully transparent
    private static bool IsVisible(IBrush? brush) => brush is ISolidColorBrush { Color.A: > 0 };

    [AvaloniaFact]
    public void HoveringAnEnabledDockButton_ShowsItsHoverBackground_AndPreviewsHaveAFrame()
    {
        var page = Show();
        try
        {
            ShowDockedAt(page.A, GalleryDockPosition.Bottom);
            var left = page.DockButton("Left");
            Assert.True(left.IsEffectivelyEnabled);
            var presenter = left.GetVisualDescendants().OfType<ContentPresenter>()
                .First(static p => p.Name == "PART_ContentPresenter");
            Assert.False(IsVisible(presenter.Background));

            var center = left.TranslatePoint(new Point(left.Bounds.Width / 2, left.Bounds.Height / 2), page.Window)!.Value;
            page.Window.MouseMove(center);
            Dispatcher.UIThread.RunJobs();

            Assert.True(IsVisible(presenter.Background));
            var frame = left.GetVisualDescendants().OfType<GalleryDockPreview>().Single().FindControl<Border>("Frame")!;
            Assert.True(IsVisible(frame.BorderBrush));
        }
        finally
        {
            page.Window.Close();
        }
    }
}
