using System.Collections.Concurrent;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.UC.Buttons;
using PicView.Core.Config;
using PicView.Core.Keybindings;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.Navigation;
using PicView.Core.Sizing;
using PicView.Core.ViewModels;
using PicView.Tests.Navigation;
using static PicView.Tests.UI.TabViewsHarness;

namespace PicView.Tests.Controls;

/// <summary>
/// The one control that draws every ordinary toolbar button from its catalog entry, and the factory that makes it.
/// </summary>
[Collection("Sequential")]
public sealed class ToolbarButtonTests : IDisposable
{
    private static readonly ToolbarButtonEntry[] Ordinary =
        [.. ToolbarButtonCatalog.Entries.Where(entry => !entry.HasOwnControl)];

    private readonly LanguageModel _previousLanguage = TranslationManager.Translation;

    public ToolbarButtonTests()
    {
        SetDefaults();
        TranslationManager.LoadLanguage("en");
    }

    public void Dispose() => TranslationManager.Swap(_previousLanguage);

    [AvaloniaFact]
    public void Create_EveryEntry_ReadsBackItsId_AndHasItsIcon()
    {
        Assert.All(ToolbarButtonCatalog.Entries, entry =>
        {
            var button = ToolbarButtonFactory.Create(entry.Id);

            Assert.Equal(entry.Id, ToolbarButtonFactory.GetId(button));
            Assert.Same(entry, ToolbarButtonFactory.EntryOf(button));
            if (entry.HasOwnControl)
            {
                Assert.IsNotType<ToolbarButton>(button);
                return;
            }

            var ordinary = Assert.IsType<ToolbarButton>(button);
            Assert.Same(entry, ordinary.Entry);
            Assert.True(ordinary.Icon is not null || ordinary.Data is not null, $"{entry.Id} shows no icon");
            Assert.True(entry.OnIcon is null || ordinary.OnIcon is not null, $"{entry.Id} shows no icon when on");
            Assert.Equal(entry.Text, ordinary.StepText?.Text);
        });

        Assert.IsType<ZoomToolbarButton>(ToolbarButtonFactory.Create(ToolbarButtonIds.Zoom));
        Assert.IsType<OneToOneToolbarButton>(ToolbarButtonFactory.Create(ToolbarButtonIds.OneToOne));
        Assert.IsType<DividerToolbarButton>(ToolbarButtonFactory.Create(ToolbarButtonIds.Divider));
    }

    [AvaloniaFact]
    public void Create_UnknownId_IsNull()
    {
        Assert.Null(ToolbarButtonFactory.Create("Removed"));
        Assert.Null(ToolbarButtonFactory.GetId(null));
        Assert.Null(ToolbarButtonFactory.GetId(new Button()));
    }

    [AvaloniaFact]
    public void IsEnabled_EveryOrdinaryButton_FollowsItsRule()
    {
        WithWindow((window, vm, tab) =>
        {
            var buttons = Array.ConvertAll(Ordinary, entry => Create(entry.Id));
            var panel = new StackPanel();
            panel.Children.AddRange(buttons);
            window.Content = panel;
            Settle(window);
            AssertFollowed("no file", on: "Open", off: "CopyFile");

            tab.Display(BitmapModel("a.jpg"));
            AssertFollowed("a file", on: "CopyFile", off: "Next");

            tab.Gallery.IsGalleryExpanded.Value = true;
            AssertFollowed("the gallery expanded", on: "Next", off: "Crop");

            tab.Gallery.IsGalleryExpanded.Value = false;
            AssertFollowed("the gallery closed", on: "Resize", off: "Next");

            vm.WindowSettings.IsSideBySide.Value = true;
            AssertFollowed("side by side", on: "CopyFile", off: "Resize");

            // One known answer each way, so buttons and entries that never change cannot agree here
            void AssertFollowed(string state, string on, string off)
            {
                Settle(window);
                Assert.All(buttons, button =>
                    Assert.True(button.IsEnabled == button.Entry.IsEnabled(vm), $"{button.Entry.Id} with {state}"));
                Assert.True(ButtonOf(on).IsEnabled);
                Assert.False(ButtonOf(off).IsEnabled);
            }

            ToolbarButton ButtonOf(string id) =>
                Assert.Single(buttons, button => string.Equals(button.Entry.Id, id, StringComparison.Ordinal));
        });
    }

    [AvaloniaFact]
    public void Toggle_FollowsItsState()
    {
        WithWindow((window, vm, _) =>
        {
            AssertToggles("TopMost", on => vm.WindowSettings.IsTopMost.Value = on, "PinImage", "UnPinImage");
            AssertToggles("AutoFit", on => vm.WindowModeState.Value = WindowModeState.Opening(on), "ScalingImage");
            AssertToggles("Looping", on => vm.WindowSettings.IsLooping.Value = on, "InfinityImage");
            AssertToggles("Scroll", on => vm.WindowSettings.IsScrollingEnabled.Value = on, "ScrollImage");
            AssertToggles("SideBySide", on => vm.WindowSettings.IsSideBySide.Value = on, "Columns2Image");

            void AssertToggles(string id, Action<bool> turn, string offIcon, string? onIcon = null)
            {
                turn(false);
                var button = Show(window, id);
                AssertShows(false, offIcon);

                turn(true);
                Settle(window);
                AssertShows(true, onIcon ?? offIcon);

                turn(false);
                Settle(window);
                AssertShows(false, offIcon);

                void AssertShows(bool isOn, string icon)
                {
                    Assert.True(button.IsOn == isOn, id);
                    Assert.Same(Resource<DrawingImage>(icon), button.Icon);
                }
            }
        });
    }

    [AvaloniaFact]
    public async Task ToolTip_FollowsTheLanguage()
    {
        await WithWindowAsync(async (window, vm, _) =>
        {
            var button = Show(window, "Print");
            Assert.Equal("Print", ToolTip.GetTip(button));

            TranslationManager.LoadLanguage("de");
            await Task.Run(vm.Translation.UpdateLanguage, TestContext.Current.CancellationToken).ConfigureAwait(true);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal("Drucken", ToolTip.GetTip(button));
        });
    }

    [AvaloniaFact]
    public void ToolTip_LanguageChangedWhileOffTheBar_IsCurrentOnceBack()
    {
        WithWindow((window, vm, _) =>
        {
            var button = Show(window, "Print");
            window.Content = null;
            TranslationManager.LoadLanguage("de");
            vm.Translation.UpdateLanguage();
            Assert.Equal("Print", ToolTip.GetTip(button));

            window.Content = button;

            Assert.Equal("Drucken", ToolTip.GetTip(button));
        });
    }

    [AvaloniaFact]
    public void ToolTip_LoopingAndScroll_FollowTheirState()
    {
        WithWindow((window, vm, _) =>
        {
            vm.Translation.UpdateLanguage();
            var settings = vm.WindowSettings;
            AssertFollows("Looping", () => settings.LoopingText.Value,
                () => settings.IsLooping.Value = !settings.IsLooping.Value);
            AssertFollows("Scroll", () => settings.ScrollingText.Value,
                () => settings.IsScrollingEnabled.Value = !settings.IsScrollingEnabled.Value);

            void AssertFollows(string id, Func<string?> text, Action toggle)
            {
                var button = Show(window, id);
                var before = text();
                Assert.NotNull(before);
                Assert.Equal(before, ToolTip.GetTip(button));

                toggle();
                Settle(window);

                Assert.NotEqual(before, text(), StringComparer.Ordinal);
                Assert.Equal(text(), ToolTip.GetTip(button));
            }
        });
    }

    [AvaloniaFact]
    public void MapButtons_DoNotRepeat_AndNameTheirMap()
    {
        Assert.All(Ordinary, entry => Assert.Equal(entry.RepeatsWhileHeld, Create(entry.Id).IsRepeatEnabled));
        Assert.False(Create("GoogleMaps").IsRepeatEnabled);
        Assert.False(Create("BingMaps").IsRepeatEnabled);
        Assert.Equal("Open in Google Maps", ToolTip.GetTip(Create("GoogleMaps")));
        Assert.Equal("Open in Bing Maps", ToolTip.GetTip(Create("BingMaps")));
    }

    [AvaloniaTheory]
    [InlineData(ToolbarButtonIds.Previous, true)]
    [InlineData(ToolbarButtonIds.Next, true)]
    [InlineData(ToolbarButtonIds.SmallNext, true)]
    [InlineData("Next10", true)]
    [InlineData(ToolbarButtonIds.RotateLeft, false)]
    public void Pressed_NavigationButton_RepeatsAtTheNavigationSpeed(string id, bool navigates)
    {
        var (window, _, button) = ShowInOwnWindow(id);
        try
        {
            var before = button.Interval;
            // Set after the button was made, as the setting may change while it is shown
            Settings.UIProperties.NavSpeed = 0.5;
            // No file is open to navigate from
            button.IsEnabled = true;
            // Hit testing reads the rendered scene
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            var center = button.TranslatePoint(new Rect(button.Bounds.Size).Center, window)!.Value;

            window.MouseDown(center, MouseButton.Left);

            Assert.True(button.IsPressed);
            Assert.Equal(navigates ? 500 : before, button.Interval);
        }
        finally
        {
            // Off the button, so it stops repeating without a click
            window.MouseMove(new Point(-10, -10), RawInputModifiers.LeftMouseButton);
            window.MouseUp(new Point(-10, -10), MouseButton.Left);
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData("Next10")]
    [InlineData("NextArchive")]
    public void StepText_Hovered_TakesTheIconsHoverColor(string id)
    {
        WithWindow((window, _, _) =>
        {
            var button = Show(window, id);
            var text = Assert.IsType<TextBlock>(button.StepText);
            Assert.Equal(ColorOf(button.Foreground), ColorOf(text.Foreground));

            button.TriggerPointerEntered();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(ColorOf(IconButton.GetHoverBrush(button.Classes)), ColorOf(text.Foreground));
            Assert.NotEqual(ColorOf(button.Foreground), ColorOf(text.Foreground));

            button.TriggerPointerExited();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(ColorOf(button.Foreground), ColorOf(text.Foreground));
        });
    }

    [AvaloniaFact]
    public void RemovedAndPutBack_FollowsAgain()
    {
        WithWindow((window, _, tab) =>
        {
            var button = Create("CopyFile");
            var panel = new StackPanel { Children = { button } };
            window.Content = panel;
            Settle(window);
            Assert.False(button.IsEnabled);

            panel.Children.Remove(button);
            tab.Display(BitmapModel("a.jpg"));
            Settle(window);
            Assert.False(button.IsEnabled);

            panel.Children.Add(button);
            Assert.True(button.IsEnabled);
        });
    }

    // A subscription that is not let go shows nothing while the button is off the bar, so it is counted once it is back
    [AvaloniaFact]
    public void RemovedAndPutBack_FollowsOnlyOnce()
    {
        WithWindow((window, vm, _) =>
        {
            var reads = 0;
            var button = new ToolbarButton(new ToolbarButtonEntry("Test", Actions.Print, "PrintGeometry", t =>
            {
                reads++;
                return t.Print;
            }, ToolbarMenu.None));
            window.Content = button;
            Settle(window);
            AssertReadsPerLanguageChange(1);

            window.Content = null;
            Settle(window);
            AssertReadsPerLanguageChange(0);

            window.Content = button;
            Settle(window);
            AssertReadsPerLanguageChange(1);

            void AssertReadsPerLanguageChange(int expected)
            {
                reads = 0;
                vm.Translation.UpdateLanguage();
                Settle(window);
                Assert.Equal(expected, reads);
            }
        });
    }

    [AvaloniaFact]
    public void Removed_AChangeStillWaitingForTheUIThread_IsNotShown()
    {
        var (window, vm, button) = ShowInOwnWindow("CopyFile");
        try
        {
            // Its own, so taking it off the bar does not take the view model from it
            button.DataContext = vm;

            RunOnAnotherThread(() => vm.WindowTabs.ActiveTab.Value.Display(BitmapModel("a.jpg")));
            window.Content = null;
            Dispatcher.UIThread.RunJobs();
            Assert.False(button.IsEnabled);

            window.Content = button;
            Assert.True(button.IsEnabled);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void TabSwitched_FollowsTheNewTab()
    {
        WithWindow((window, vm, a) =>
        {
            vm.Translation.UpdateLanguage();
            vm.WindowSettings.IsLooping.Value = false;
            var t = TranslationManager.Translation;
            FileInfo[] files = [new("a.jpg"), new("b.jpg")];
            var b = vm.WindowTabs.InsertTab(1);
            OpenAt(a, 0);
            OpenAt(b, 1);
            a.Orientation.Flip();
            var flip = Create("Flip");
            var next = Create("Next");
            var last = Create("Last");
            window.Content = new StackPanel { Children = { flip, next, last } };
            Settle(window);
            AssertShows(t.Unflip, -1, canGoForward: true);

            vm.WindowTabs.SelectTab(b);
            Settle(window);
            AssertShows(t.Flip, 1, canGoForward: false);

            // The old tab is let go: whatever it does now changes nothing
            a.Orientation.Flip();
            OpenAt(a, 1);
            Settle(window);
            AssertShows(t.Flip, 1, canGoForward: false);
            OpenAt(a, 0);
            a.Orientation.Flip();
            Settle(window);
            AssertShows(t.Flip, 1, canGoForward: false);

            // The new one is followed
            OpenAt(b, 0);
            b.Orientation.Flip();
            Settle(window);
            AssertShows(t.Unflip, -1, canGoForward: true);
            OpenAt(a, 1);
            Settle(window);
            AssertShows(t.Unflip, -1, canGoForward: true);

            // Upright, since showing an image resets the orientation
            void OpenAt(TabViewModel tab, int index)
            {
                tab.Display(BitmapModel(files[index].Name));
                tab.Initialize();
                tab.ImageIterator!.Initialize(files, index);
            }

            void AssertShows(string? tip, double scaleX, bool canGoForward)
            {
                Assert.Equal(tip, ToolTip.GetTip(flip));
                Assert.Equal(scaleX, Assert.IsType<ScaleTransform>(flip.RenderTransform).ScaleX);
                Assert.Equal(canGoForward, next.IsEnabled);
                Assert.Equal(canGoForward, last.IsEnabled);
            }
        });
    }

    [AvaloniaFact]
    public async Task StateChangedOnAPoolThread_Updates()
    {
        await WithWindowAsync(async (window, _, tab) =>
        {
            var copy = Show(window, "CopyFile");
            Assert.False(copy.IsEnabled);

            await Task.Run(() => tab.Display(BitmapModel("a.jpg")), TestContext.Current.CancellationToken)
                .ConfigureAwait(true);
            Dispatcher.UIThread.RunJobs();

            Assert.True(copy.IsEnabled);
        });
    }

    [AvaloniaFact]
    public void TwoWindows_KeepTheirOwnState()
    {
        var (firstWindow, firstVm, first) = ShowInOwnWindow("Looping");
        var (secondWindow, secondVm, second) = ShowInOwnWindow("Looping");
        try
        {
            firstVm.WindowSettings.IsLooping.Value = false;
            secondVm.WindowSettings.IsLooping.Value = false;

            firstVm.WindowSettings.IsLooping.Value = true;

            Assert.True(first.IsOn);
            Assert.False(second.IsOn);
        }
        finally
        {
            firstWindow.Close();
            secondWindow.Close();
        }
    }

    // A window has no active tab, or one that is disposed, while it closes
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void ActiveTabGone_IsSkipped(bool isNull)
    {
        var errors = new ConcurrentQueue<Exception>();
        using var recording = TabFixture.RecordUnhandled(errors);
        var (window, vm, flip) = ShowInOwnWindow("Flip");
        try
        {
            vm.Translation.UpdateLanguage();
            var tab = vm.WindowTabs.ActiveTab.Value;
            tab.Display(BitmapModel("a.jpg"));
            tab.Initialize();
            tab.ImageIterator!.Initialize([new FileInfo("a.jpg"), new FileInfo("b.jpg")], 0);
            var next = Show(window, "Next");
            Assert.True(next.IsEnabled);
            window.Content = flip;
            tab.Orientation.Flip();
            AssertStillFlipped(flip);

            // A change that waits for the UI thread finds the tab gone by the time it shows
            RunOnAnotherThread(tab.Orientation.Flip);
            TakeAway();
            Dispatcher.UIThread.RunJobs();
            AssertStillFlipped(flip);

            vm.Translation.UpdateLanguage();
            AssertStillFlipped(flip);
            // Others that follow the active tab do not expect it to be gone, so theirs are left out
            Assert.DoesNotContain(errors, e => e.ToString().Contains(nameof(ToolbarButton), StringComparison.Ordinal));

            // Only the button follows anything as it goes on the bar, so no error at all is expected from here
            errors.Clear();
            window.Content = null;
            window.Content = flip;
            AssertStillFlipped(flip);

            var opened = Create("Flip");
            window.Content = opened;
            Assert.Equal("Flip", ToolTip.GetTip(opened));

            // The tab still holds the flag that enabled it, but there is nothing left to navigate
            window.Content = next;
            Assert.False(next.IsEnabled);
            var openedNext = Create("Next");
            window.Content = openedNext;
            Assert.False(openedNext.IsEnabled);
            Assert.Empty(errors);

            void TakeAway()
            {
                if (isNull)
                {
                    vm.WindowTabs.ActiveTab.Value = null!;
                    return;
                }

                tab.Dispose();
            }
        }
        finally
        {
            window.Close();
        }

        static void AssertStillFlipped(ToolbarButton button)
        {
            Assert.Equal(TranslationManager.Translation.Unflip, ToolTip.GetTip(button));
            Assert.Equal(-1, Assert.IsType<ScaleTransform>(button.RenderTransform).ScaleX);
        }
    }

    [AvaloniaFact]
    public void SizeAndBorder_SetFromOutside_ReplaceTheEntrys()
    {
        WithWindow((window, _, _) =>
        {
            var button = Create("Next");
            window.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { button } };
            Settle(window);
            Assert.Equal(80, button.Bounds.Width);

            // As the bar does with its buttons
            ResponsiveToolbarPanel.PrepareButton(button);
            button.BorderThickness = new Thickness(1, 0, 0, 0);
            Settle(window);
            Assert.Equal((double.NaN, 38, 80), (button.Width, button.MinWidth, button.MaxWidth));
            Assert.Equal(new Thickness(1, 0, 0, 0), button.BorderThickness);
            Assert.Equal(38, button.Bounds.Width);

            button.Width = 50;
            Settle(window);
            Assert.Equal(50, button.Bounds.Width);
        });
    }

    private static ToolbarButton Create(string id) =>
        Assert.IsType<ToolbarButton>(ToolbarButtonFactory.Create(id));

    private static ToolbarButton Show(Window window, string id)
    {
        var button = Create(id);
        window.Content = button;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        return button;
    }

    private static (Window Window, MainWindowViewModel Vm, ToolbarButton Button) ShowInOwnWindow(string id)
    {
        var core = new CoreViewModel(null, _ => new ImageModel(), saveSettings: static () => ValueTask.FromResult(true));
        // Before the view model, whose first tab takes the services it navigates with from here
        core.InitializeNavigation(TestTabServices.For(core.SharedCache), new NavigationService());
        var vm = new MainWindowViewModel(core, core.Translation, core.AppSettings, core.GallerySettings);
        var window = new Window { DataContext = vm };
        window.Show();
        return (window, vm, Show(window, id));
    }

    // Waits without running what it posts to the UI thread
    private static void RunOnAnotherThread(Action action)
    {
        var thread = new Thread(() => action());
        thread.Start();
        thread.Join();
    }

    private static T Resource<T>(string key)
    {
        Assert.True(Application.Current!.TryFindResource(key, out var resource), key);
        return Assert.IsType<T>(resource);
    }

    private static Color ColorOf(IBrush? brush) => Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color;
}
