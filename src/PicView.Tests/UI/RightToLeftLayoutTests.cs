using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.DragAndDrop;
using PicView.Avalonia.MacOS.Views;
using PicView.Avalonia.Views.Menu;
using PicView.Avalonia.Views.UC.Buttons;
using PicView.Avalonia.Views.UC.Previews;
using PicView.Core.Config;
using PicView.Core.Gallery;
using PicView.Core.Localization;
using PicView.Core.ToolWindows;
using PicView.Core.ViewModels;
using PicView.Tests.WindowBehavior;
using static PicView.Tests.UI.InterfaceDirectionTests;
using static PicView.Tests.UI.RightToLeftValueTests;
using static PicView.Tests.UI.TabViewsHarness;
using AboutView = PicView.Avalonia.Views.Main.AboutView;
using AnalogClock = PicView.Avalonia.Views.UC.Interactable.AnalogClock;
using BottomBar = PicView.Avalonia.Views.Components.BottomBar;
using BatchResizeView = PicView.Avalonia.Views.Main.BatchResizeView;
using DirectoryIcon = PicView.Avalonia.Views.UC.Decorations.DirectoryIcon;
using EffectsView = PicView.Avalonia.Views.Main.EffectsView;
using LinkChain = PicView.Avalonia.Views.UC.Decorations.LinkChain;
using PrintPreviewView = PicView.Avalonia.Views.Main.PrintPreviewView;
using SettingsView = PicView.Avalonia.Views.Main.SettingsView;
using ZipIcon = PicView.Avalonia.Views.UC.Decorations.ZipIcon;
using CropControl = PicView.Avalonia.Views.UC.Interactable.CropControl;
using ImageInfoView = PicView.Avalonia.Views.Main.ImageInfoView;
using NavigationDialog = PicView.Avalonia.Views.UC.PopUps.NavigationDialog;
using MainView = PicView.Avalonia.Views.Main.MainView;
using MouseButton = Avalonia.Input.MouseButton;
using NavigableView = PicView.Avalonia.Views.Components.NavigableView;
using Path = Avalonia.Controls.Shapes.Path;
using SingleImageResizeView = PicView.Avalonia.Views.Main.SingleImageResizeView;
using SpinWaiter = PicView.Avalonia.Views.UC.Decorations.SpinWaiter;

namespace PicView.Tests.UI;

/// <summary>
/// With a right to left language the interface is mirrored, while what shows an image, and what names a side of the
/// screen, stays where it is.
/// </summary>
[Collection("Sequential")]
public class RightToLeftLayoutTests
{
    // The icons of the actions that go to another image or folder
    private static readonly string[] NavigationImages =
        ["NextImage", "PrevImage", "FirstImage", "LastImage", "NextFolderImage", "PrevFolderImage"];

    public RightToLeftLayoutTests()
    {
        SetDefaults();
        TranslationManager.Init();
    }

    [AvaloniaFact]
    public void ImageArea_StaysLeftToRight() => RightToLeft(() => WithWindow((window, _, tab) =>
    {
        var nav = ShowIn(window, tab);

        Assert.True(MiddleOf(nav.ClickArrowLeft, window) < MiddleOf(nav.ClickArrowRight, window));
        Assert.False(IsMirrored(Assert.IsAssignableFrom<Control>(nav.Viewer), window));
        Assert.False(IsMirrored(nav.GalleryView, window));
    }));

    [AvaloniaFact]
    public void HoverBar_LooksTheSameInEveryLanguage()
    {
        var expected = Places();

        Assert.Equal(11, expected.Length);
        RightToLeft(() => Assert.Equal(expected, Places()));
        return;

        (string? Name, double Middle, bool IsMirrored)[] Places()
        {
            (string?, double, bool)[] places = [];
            WithWindow((window, _, tab) =>
            {
                var bar = ShowIn(window, tab).HoverBar;
                places = bar.GetVisualDescendants().OfType<Control>()
                    .Where(static c => c is IconButton or DraggableProgressBar)
                    .Select(c => (c.Name, Math.Round(MiddleOf(c, window), 1),
                        IsMirrored(c, window) || c is Button b && IconsOf(b).Any(icon => IsMirrored(icon, window))))
                    .ToArray();
            });
            return places;
        }
    }

    // The user chooses the buttons and their order, so a language does not move them
    [AvaloniaTheory]
    [InlineData(800, null)]
    // With a divider, which spreads the buttons to both ends
    [InlineData(800, new[]
        { ToolbarButtonIds.Print, ToolbarButtonIds.Divider, ToolbarButtonIds.Zoom, ToolbarButtonIds.Next100 })]
    // Too narrow for all of them, so the overflow button shows
    [InlineData(200, null)]
    public void BottomBar_KeepsEveryButtonWhereTheUserPutIt(double width, string[]? layout)
    {
        Settings.UIProperties.ToolbarButtons = layout;
        var expected = Places();

        Assert.NotEmpty(expected);
        RightToLeft(() => Assert.Equal(expected, Places()));
        return;

        (string Name, double Middle)[] Places()
        {
            (string, double)[] places = [];
            var bar = new BottomBar { Width = width };
            Show(bar, window => places = bar.ButtonsPanel.Children.Append(bar.OverflowButton).Append<Control>(bar.ResizeGrip)
                .Where(static c => c.IsVisible)
                .Select(c => (ToolbarButtonFactory.GetId(c as Button) ?? c.Name!, Math.Round(MiddleOf(c, window), 1)))
                .ToArray());
            return places;
        }
    }

    [AvaloniaFact]
    public void InterfacePreview_ShowsTheBottomBarAsItIs() => RightToLeft(() =>
    {
        var preview = new InterfacePreview();
        Show(preview, window =>
        {
            var buttons = preview.ToolbarButtons.Children;
            Assert.True(MiddleOf(buttons[0], window) < MiddleOf(buttons[^1], window));
            Assert.All(buttons, b => Assert.All(IconsOf((Button)b), icon => Assert.False(IsMirrored(icon, window))));
        });
    });

    [AvaloniaFact]
    public void MenusAndToolTips_OfTheImageArea_FollowTheInterface() => RightToLeft(() =>
    {
        Control[] popups = [new ContextMenu(), new ToolTip(), new MenuFlyoutPresenter(), new FlyoutPresenter()];
        var imageArea = new StackPanel { FlowDirection = FlowDirection.LeftToRight };
        imageArea.Children.AddRange(popups);
        Show(imageArea, _ => Assert.All(popups, p => Assert.Equal(FlowDirection.RightToLeft, p.FlowDirection)));
    });

    [AvaloniaFact]
    public void CropSelection_StaysOverItsPixels() => RightToLeft(() => WithWindow((window, vm, tab) =>
    {
        vm.ImageWidth.Value = vm.ScrollViewerWidth.Value = 400;
        vm.ImageHeight.Value = vm.ScrollViewerHeight.Value = 300;
        tab.Display(BitmapModel("a.jpg"));
        tab.Zoom.SetFitScale(1);
        tab.Crop = new CropViewModel(tab.Zoom, 400, 300, tab.Orientation);
        var crop = Assert.IsType<CropControl>(ViewOf(tab));
        window.Content = new ContentControl { Content = crop };
        Settle(window);

        tab.Crop.SetSelection(20, 30, 100, 100);
        crop.UpdateSelectionLayout();
        Settle(window);

        // The selection's middle is at pixel 70 and the image's at 200
        Assert.Equal(-130, MiddleOf(crop.MainRectangle, window) - MiddleOf(crop, window), 1);
    }));

    [AvaloniaFact]
    public void DockedTool_AtTheLeft_IsAtTheScreensLeftAndMirroredInside() => RightToLeft(() =>
    {
        var content = new Border();
        var view = new Border();
        var dock = new ToolWindowDock { Children = { content } };
        dock.Dock(view, ToolWindowEdge.Left, 200, canResize: true);
        Show(dock, window =>
        {
            Assert.True(MiddleOf(view, window) < MiddleOf(content, window));
            Assert.Equal(FlowDirection.RightToLeft, view.FlowDirection);
            Assert.Equal(FlowDirection.RightToLeft, content.FlowDirection);

            // Shown elsewhere, it has the direction of what it is shown in
            dock.Undock(view);
            Assert.Equal(FlowDirection.LeftToRight, new Border { Child = view }.FlowDirection);
            Assert.Equal(FlowDirection.LeftToRight, view.FlowDirection);
        });
    });

    [AvaloniaFact]
    public void SearchResult_IsReadableAndStartsAtTheRight() => RightToLeft(() =>
    {
        var text = new HighlightableTextBlock { Text = "L", FontSize = 40, Foreground = Brushes.Black };
        var window = new Window
            { Width = 200, Height = 60, Content = new Border { Background = Brushes.White, Child = text } };
        window.Show();
        try
        {
            var ink = InkPerColumn(window);
            var first = Array.FindIndex(ink, static count => count > 0);
            var last = Array.FindLastIndex(ink, static count => count > 0);

            Assert.InRange(first, 101, 199);
            // An L has its stem at its left, also when it is not a mirror image
            Assert.True(ink[(first + last) / 2] < ink[first..last].Max());
            Assert.True(Array.IndexOf(ink, ink.Max()) < (first + last) / 2);
        }
        finally
        {
            window.Close();
        }
    });

    // In a right to left panel, as the toolbar button picker's is, and the overflow menu
    [AvaloniaFact]
    public void ToolbarButtons_LookAsTheyDoInTheBottomBar() => RightToLeft(() =>
    {
        var buttons = ToolbarButtonIds.All.Select(static id => ToolbarButtonFactory.Create(id)!).ToArray();
        var panel = new WrapPanel();
        panel.Children.AddRange(buttons);
        Show(panel, window =>
        {
            Assert.Equal(FlowDirection.RightToLeft, panel.FlowDirection);
            Assert.All(buttons, b => Assert.False(IsMirrored(b, window), ToolbarButtonFactory.GetId(b)));
            Assert.All(buttons, b => Assert.All(IconsOf(b), icon => Assert.False(IsMirrored(icon, window))));
        });
    });

    // A shape that looks the same as its mirror image may be mirrored. One that does not, such as a logo, may not, unless
    // it points somewhere
    [AvaloniaTheory]
    [InlineData(typeof(AboutView))]
    [InlineData(typeof(BatchResizeView))]
    [InlineData(typeof(EffectsView))]
    [InlineData(typeof(ImageInfoView))]
    [InlineData(typeof(PrintPreviewView))]
    [InlineData(typeof(SettingsView))]
    [InlineData(typeof(SingleImageResizeView))]
    [InlineData(typeof(DirectoryIcon))]
    [InlineData(typeof(LinkChain))]
    [InlineData(typeof(ZipIcon))]
    public void ViewIcons_ThatPointNowhere_AreNotMirrored(Type type) => RightToLeft(() => WithWindow((window, vm, _) =>
    {
        vm.Core.BatchResize = NewBatchResize();
        var view = (Control)Activator.CreateInstance(type)!;
        view.DataContext = view is ImageInfoView or SingleImageResizeView ? vm : vm.Core;
        window.Width = 900;
        window.Height = 900;
        window.Content = new Border { Child = view };
        Settle(window);

        var shapes = view.GetVisualDescendants().OfType<Path>().Where(static p => p.Data is not null).ToArray();
        Assert.NotEmpty(shapes);
        var wrong = shapes
            .Where(p => IsMirrored(p, window) && !p.Classes.Contains("resizeGrip") && !PointsSomewhere(p) &&
                        !IsItsOwnMirrorImage(p))
            .Select(static p => $"{p.Parent?.GetType().Name} > {p.Classes} {p.Data!.Bounds} {p.Data}").Distinct();
        Assert.Empty(wrong);
    }));

    [AvaloniaTheory]
    [InlineData("he")]
    [InlineData("ar")]
    [InlineData("fa")]
    public void BatchResizeChoices_ShowTheirLettersWhole(string language)
    {
        // The app's font has no letters of these languages, and those of the font that has them are taller
        TranslationManager.LoadLanguage(language);
        try
        {
            RightToLeft(() => WithWindow((window, vm, _) =>
            {
                vm.Core.BatchResize = NewBatchResize();
                var batch = new BatchResizeView { DataContext = vm.Core };
                window.Width = 900;
                window.Height = 900;
                window.Content = batch;
                foreach (var tab in (string[])["ResizeSettingsTabItem", "ThumbnailTabItem"])
                {
                    batch.FindControl<TabItem>(tab)!.IsSelected = true;
                    Settle(window);
                    var texts = batch.GetVisualDescendants().OfType<ComboBox>().Where(static c => c.IsEffectivelyVisible)
                        .Select(static c => c.GetVisualDescendants().OfType<TextBlock>()
                            .Single(static t => t.IsEffectivelyVisible && t.Text is { Length: > 0 })).ToArray();
                    Assert.NotEmpty(texts);
                    Assert.All(texts, static text => Assert.True(text.TextLayout.Height <= text.Bounds.Height + 0.1,
                        $"{text.Text} is {text.TextLayout.Height} high in {text.Bounds.Height}"));
                }
            }));
        }
        finally
        {
            TranslationManager.LoadLanguage("en");
        }
    }

    [AvaloniaFact]
    public void ButtonIcons_OnlyADirectionalOneIsMirrored() => RightToLeft(() =>
    {
        var next = Assert.IsType<DrawingImage>(Resource("NextImage"));
        var arrow = Assert.IsType<StreamGeometry>(Resource("ArrowRightGeometry"));
        Button[] directional =
        [
            new IconButton { Icon = next, IsIconDirectional = true },
            new IconButton { Data = arrow, IsIconDirectional = true }
        ];
        Button[] others =
        [
            new IconButton { Icon = next }, new IconButton { Data = arrow },
            new TextIconButton { Icon = next }, new TextIconButton { Data = arrow }
        ];
        var panel = new StackPanel();
        panel.Children.AddRange([.. directional, .. others]);
        Show(panel, window =>
        {
            Assert.All(directional, b => Assert.True(IsMirrored(Assert.Single(IconsOf(b)), window)));
            Assert.All(others, b => Assert.False(IsMirrored(Assert.Single(IconsOf(b)), window)));
        });
    });

    // Next points right wherever it is, as the Right arrow key does
    [AvaloniaTheory]
    [InlineData(typeof(MainContextMenu))]
    [InlineData(typeof(NavigationContextMenu))]
    [InlineData(typeof(MainMenu))]
    public void MenuIcons_OfNextAndPrevious_AreNotMirrored(Type type) => RightToLeft(() =>
    {
        var sources = NavigationImages.Select(Resource).ToHashSet();
        var items = ((Control)Activator.CreateInstance(type)!).GetLogicalDescendants().OfType<MenuItem>()
            .Where(i => i.Icon is Image image && sources.Contains(image.Source)).ToArray();
        Assert.Equal(10, items.Length);
        // Out of the menu, which has them in submenus that are not open
        var panel = new StackPanel();
        foreach (var item in items)
        {
            var image = (Image)item.Icon!;
            item.Icon = null;
            panel.Children.Add(image);
        }

        Show(panel, window => Assert.All(panel.Children, image => Assert.False(IsMirrored(image, window))));
    });

    [AvaloniaFact]
    public void NavigationDialogIcons_AreNotMirrored() => RightToLeft(() => WithWindow((window, vm, _) =>
    {
        var dialog = new NavigationDialog { DataContext = vm };
        window.Content = new Panel { Children = { dialog } };
        Settle(window);

        var icons = dialog.GetVisualDescendants().OfType<TextIconButton>().SelectMany(IconsOf).ToArray();
        Assert.True(icons.Length >= 10);
        Assert.All(icons, icon => Assert.False(IsMirrored(icon, window)));
    }));

    [AvaloniaFact]
    public void MenuShapes_AreNotMirrored() => RightToLeft(() =>
    {
        var copy = new Path { Data = Resource("CopyGeometry") as Geometry, Width = 9, Height = 9 };
        var check = new MenuItem { Header = "a", ToggleType = MenuItemToggleType.CheckBox, IsChecked = true };
        var menu = new ContextMenu { Items = { new MenuItem { Header = "c", Icon = copy }, check } };
        Show(menu, window =>
        {
            Assert.False(IsMirrored(copy, window));
            var mark = check.GetVisualDescendants().OfType<ContentControl>()
                .Single(static c => c.Name is "PART_ToggleIconPresenter").GetVisualDescendants().OfType<Path>().Single();
            Assert.False(IsMirrored(mark, window));
        });
    });

    [AvaloniaFact]
    public void DateFields_KeepTheirOrder() => RightToLeft(() =>
    {
        var input = new DateTimeInput { SelectedDateTime = new DateTime(2024, 3, 10, 14, 30, 0) };
        Show(input, window => Assert.True(MiddleOf(input.HourBox!, window) < MiddleOf(input.MinuteBox!, window)));
    });

    [AvaloniaFact]
    public void Clock_RunsClockwise() => RightToLeft(() =>
    {
        var clock = new AnalogClock();
        Show(clock, window => Assert.True(MiddleOf(Number("3"), window) > MiddleOf(Number("9"), window)));
        return;

        Button Number(string hour) => clock.GetVisualDescendants().OfType<Button>()
            .Single(b => b.Content is TextBlock { Text: { } text } && text == hour);
    });

    [AvaloniaFact]
    public void Spinner_TurnsClockwise() => RightToLeft(() =>
    {
        var spinner = new SpinWaiter();
        Show(spinner, window =>
        {
            var arc = spinner.GetVisualDescendants().OfType<Arc>().Single();
            // Turning keeps the sign, a mirror changes it
            Assert.True(arc.TransformToVisual(window)!.Value.GetDeterminant() > 0);
        });
    });

    [AvaloniaFact]
    public void WrappedText_ShowsItsFirstLetterWhole() => RightToLeft(() =>
    {
        const string firstLine = "העבר קבצים";
        var line = new TextBlock { Text = firstLine };
        line.Measure(Size.Infinity);
        // Wide enough for the first line, but not for the space it wraps at
        var wrapped = new TextBlock
        {
            Text = firstLine + " העבר", TextWrapping = TextWrapping.Wrap, Width = Math.Ceiling(line.DesiredSize.Width),
            Foreground = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Center
        };
        Show(new Border { Background = Brushes.White, Child = wrapped }, window =>
        {
            Assert.Equal(2, wrapped.TextLayout.TextLines.Count);
            var ink = InkPerColumn(window).Sum();
            // All of its ink, as nothing is cut off it
            wrapped.ClipToBounds = false;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(InkPerColumn(window).Sum(), ink);
        });
    });

    [AvaloniaFact]
    public void WindowTitle_IsCenteredBetweenTheIconAndTheButtons() => RightToLeft(() =>
    {
        // A text's padding is not mirrored with the layout. The two window buttons are at the left here, the icon at
        // the right, where the padding stands in for a second button
        var title = new TextBlock { Classes = { "windowTitle" } };
        Show(title, _ => Assert.Equal(new Thickness(0, 0, 30, 0), title.Padding));
    });

    [AvaloniaFact]
    public void DropDownMenuHeadings_KeepTheirDistanceToTheEdge() => RightToLeft(() => WithWindow((window, vm, _) =>
    {
        vm.Translation.Favorites.Value = "Favorites";
        vm.Translation.RecentFiles.Value = "Recent files";
        var menu = new DropDownMenu(window) { DataContext = vm, IsOpen = true };
        window.Content = menu;
        Settle(window);
        var border = menu.FindControl<Border>("MainBorder")!;
        string[] headings = ["Favorites", "Recent files"];
        var texts = menu.GetVisualDescendants().OfType<TextBlock>().Where(t => headings.Contains(t.Text)).ToArray();

        Assert.Equal(2, texts.Length);
        Assert.All(texts, text =>
        {
            // Not mirrored itself, so its right side is where its text starts
            var start = text.TranslatePoint(new Point(text.Bounds.Width - text.Padding.Right, 0), window)!.Value.X;
            var edge = border.TranslatePoint(new Point(0, 0), window)!.Value.X;
            Assert.InRange(edge - start, 15, 20);
        });
    }));

    [AvaloniaTheory]
    [InlineData(false, 0, false, true)]
    [InlineData(false, 2, true, false)]
    [InlineData(true, 0, true, false)]
    [InlineData(true, 2, false, true)]
    public void TabMenu_CloseTabsToASide_ClosesTheTabsSeenAtThatSide(bool isRightToLeft, int tabIndex, bool closesLeft,
        bool closesRight)
    {
        if (isRightToLeft)
        {
            RightToLeft(Test);
        }
        else
        {
            Test();
        }

        return;

        void Test() => WithWindow((window, vm, _) =>
        {
            var main = new MainView();
            window.Content = WithPopups(main);
            vm.Translation.CloseTabsToTheLeft.Value = "left";
            vm.Translation.CloseTabsToTheRight.Value = "right";
            vm.WindowTabs.CreateTab();
            vm.WindowTabs.CreateTab();
            Settle(window);
            var tabs = vm.WindowTabs.Tabs.Value;
            Assert.Equal(3, tabs.Count);
            var clicked = tabs[tabIndex];
            var item = Assert.IsAssignableFrom<Control>(main.MainTabControl.ContainerFromIndex(tabIndex));
            var menu = item.ContextMenu!;
            item.RaiseEvent(new ContextRequestedEventArgs());
            Assert.True(menu.IsOpen);
            var left = menu.Items.OfType<MenuItem>().Single(static i => i.Header is "left");
            var right = menu.Items.OfType<MenuItem>().Single(static i => i.Header is "right");

            Assert.Equal(closesLeft, left.IsEnabled);
            Assert.Equal(closesRight, right.IsEnabled);
            var command = closesLeft ? left.Command! : right.Command!;
            menu.Close();
            command.Execute(null);
            Assert.Equal([clicked], vm.WindowTabs.Tabs.Value);
        });
    }

    [AvaloniaFact]
    public void ResizeGrip_ResizesTheCornerItIsIn()
    {
        Assert.Equal(WindowDecorationsElementRole.ResizeSE, RoleOfGrip(isAtTheLeft: false));
        RightToLeft(() => Assert.Equal(WindowDecorationsElementRole.ResizeSW, RoleOfGrip(isAtTheLeft: true)));
        return;

        WindowDecorationsElementRole RoleOfGrip(bool isAtTheLeft)
        {
            var role = WindowDecorationsElementRole.None;
            WithWindow((window, vm, _) =>
            {
                vm.Core.BatchResize = NewBatchResize();
                var view = new BatchResizeView { DataContext = vm.Core };
                window.Width = 900;
                window.Height = 900;
                window.Content = view;
                Settle(window);
                var grip = view.GetVisualDescendants().OfType<Path>()
                    .Single(static p => p.Classes.Contains("resizeGrip"));
                Assert.Equal(isAtTheLeft, MiddleOf(grip, window) < MiddleOf(view, window));
                role = WindowDecorationProperties.GetElementRole(grip);
            });
            return role;
        }
    }

    [AvaloniaFact]
    public void MacOSTitleBar_KeepsClearOfTheWindowButtonsAtTheLeft() => RightToLeft(() => WithWindow((window, _, _) =>
    {
        var bar = new MacOSTitlebar { Height = 30 };
        window.Width = 600;
        window.Content = bar;
        Settle(window);

        var menu = bar.DropDownMenuButton;
        Assert.True(MiddleOf(menu, window) - menu.Bounds.Width / 2 >= 72);
        // The first after the window buttons, as the bar is mirrored
        Assert.True(MiddleOf(menu, window) < MiddleOf(bar.EditableTitlebar, window));
    }));

    [AvaloniaFact]
    public void GalleryDockPreview_AtTheLeft_ShowsTheStripAtTheLeft() => RightToLeft(() =>
    {
        var preview = new GalleryDockPreview { Position = GalleryDockPosition.Left };
        Show(preview, window => Assert.True(MiddleOf(preview.Strip, window) < MiddleOf(preview.Frame, window)));
    });

    [AvaloniaFact]
    public void FadeButtonsPreview_ShowsTheGalleryButtonWhereItIs() => RightToLeft(() => WithWindow((window, _, tab) =>
    {
        window.Width = 800;
        window.Height = 600;
        var view = new NavigableView(tab);
        // Hidden while the bottom toolbar shows
        view.GalleryShortcut.IsVisible = true;
        window.Content = view;
        Settle(window);
        Assert.True(MiddleOf(view.GalleryShortcut, window) > MiddleOf(view, window));

        var preview = new FadeButtonsPreview();
        window.Content = preview;
        Settle(window);
        Assert.True(MiddleOf(preview.GalleryShortcut, window) > MiddleOf(preview.Frame, window));
        // The title's window buttons are at the left, as in the interface
        Assert.True(MiddleOf(preview.WindowButtons, window) < MiddleOf(preview.Frame, window));
        Assert.False(IsMirrored(preview.HoverBar, window));
    }));

    [AvaloniaFact]
    public void HoverBarPreview_ShowsTheHoverBarAsItIs() => RightToLeft(() =>
    {
        var preview = new HoverBarPreview();
        Show(preview, window =>
        {
            Assert.True(MiddleOf(preview.Buttons, window) < MiddleOf(preview.Slider, window));
            Assert.False(IsMirrored(preview.Bar, window));
        });
    });

    [AvaloniaFact]
    public void BottomBarPreview_ShowsTheBottomBarAsItIs() => RightToLeft(() =>
    {
        var preview = new BottomBarPreview();
        Show(preview, window =>
        {
            var buttons = preview.Buttons.Children;
            Assert.True(MiddleOf(buttons[0], window) < MiddleOf(buttons[^1], window));
            Assert.All(buttons, b => Assert.All(IconsOf((Button)b), icon => Assert.False(IsMirrored(icon, window))));
        });
    });

    [AvaloniaFact]
    public void Previews_OfMacOS_ShowTheWindowButtonsAtTheLeft() => RightToLeft(() =>
    {
        var fade = new FadeButtonsPreview { IsMacLook = true };
        Show(fade, window => Assert.True(MiddleOf(fade.MacLights, window) < MiddleOf(fade.Frame, window)));
        var preview = new InterfacePreview { IsMacLook = true };
        Show(preview, window =>
        {
            Assert.True(MiddleOf(preview.MacLights, window) < MiddleOf(preview.Frame, window));
            // Red is the first of the three
            var lights = preview.MacLights.GetVisualDescendants().OfType<Ellipse>().ToArray();
            Assert.True(MiddleOf(lights[0], window) < MiddleOf(lights[2], window));
        });
    });

    [AvaloniaTheory]
    [InlineData(FlowDirection.RightToLeft)] // a tab, which the strip mirrors
    [InlineData(FlowDirection.LeftToRight)] // an image view, which mirrors itself back
    public void DraggedTab_Snapshot_LooksAsOnTheScreen(FlowDirection direction) => RightToLeft(() =>
    {
        var start = new Border { Width = 30, Background = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Left };
        var dragged = new Border { FlowDirection = direction, Background = Brushes.White, Child = start };
        Show(new Panel { Children = { dragged } }, window =>
        {
            var onScreen = MiddleOf(start, window);
            using var snapshot = Assert.IsType<Bitmap>(DraggableTabControl.CaptureVisual(dragged), exactMatch: false);

            // Shown as an image, which layout never mirrors
            Show(new Image { Source = snapshot, Stretch = Stretch.Fill }, shown =>
            {
                var ink = InkPerColumn(shown);
                Assert.Equal(onScreen, (Array.FindIndex(ink, static count => count > 0)
                                        + Array.FindLastIndex(ink, static count => count > 0)) / 2d, 1d);
            });
        });
    });

    [AvaloniaFact]
    public void TabDraggedFromAnotherWindow_IsShownAtThePointer() => RightToLeft(() =>
    {
        var tabs = new DraggableTabControl { ItemsSource = new[] { "One", "Two" } };
        Show(tabs, window =>
        {
            using var snapshot = new RenderTargetBitmap(new PixelSize(100, 30));
            tabs.ExternalDragEnter(snapshot, 100);
            tabs.ExternalDragOver(window.PointToScreen(new Point(200, 10)));
            window.UpdateLayout();

            var preview = window.GetVisualDescendants().OfType<Image>().Single(i => i.Source == snapshot);
            Assert.Equal(200, MiddleOf(preview, window), 1d);
            tabs.ExternalDragLeave();
        });
    });

    [AvaloniaFact]
    public void HiddenInterface_MacOSButtons_StayAtTheLeft() => RightToLeft(() => WithWindow((window, vm, _) =>
    {
        vm.WindowSettings.ShowInterface.Value = false;
        Assert.False(vm.IsUIShown.Value);
        var main = new MainView();
        main.MoveAltButtonsToTheLeft();
        window.Content = main;
        window.Width = 800;
        Settle(window);

        Assert.True(MiddleOf(main.AltClose, window) < MiddleOf(main.AltRestore, window));
        Assert.True(MiddleOf(main.AltRestore, window) < MiddleOf(main.AltTitleBorder, window));
        Assert.True(MiddleOf(main.AltClose, window) < 100);
        // The line between the buttons and the title is the title's left one
        Assert.False(IsMirrored(main.AltTitleBorder, window));
        // The title is a sentence of the interface's language
        Assert.Equal(FlowDirection.RightToLeft, main.AltTitleBorder.Child!.FlowDirection);
    }));

    [AvaloniaFact]
    public void DockedTool_LanguageChanges_TurnsButStaysAtItsEdge()
    {
        var view = new Border();
        var dock = new ToolWindowDock { Children = { new Border() } };
        dock.Dock(view, ToolWindowEdge.Left, 200, canResize: true);
        Show(dock, window =>
        {
            var middle = MiddleOf(view, window);
            RightToLeft(() =>
            {
                Settle();
                Assert.Equal(FlowDirection.RightToLeft, view.FlowDirection);
                Assert.Equal(middle, MiddleOf(view, window), 1d);
            });
            Settle();
            Assert.Equal(FlowDirection.LeftToRight, view.FlowDirection);

            void Settle()
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
            }
        });
    }

    [AvaloniaFact]
    public void DraggedToolbarButton_IsShownAtThePointer() => RightToLeft(() =>
    {
        var source = new Border { Background = Brushes.White };
        Show(source, window =>
        {
            // The ghost's popup belongs to the window, so it opens in the window's own layers
            EnablePopups(window.GetVisualDescendants().OfType<VisualLayerManager>().First());
            Task<ToolbarButtonDrop?>? drag = null;
            source.PointerPressed += (_, e) =>
                drag = ToolbarButtonDragDrop.DragWithGhostAsync(source, e, ToolbarButtonIds.Print);
            window.MouseDown(new Point(100, 100), MouseButton.Left);
            // The ghost is 20 to the left of the pointer, so here it is at the window's left edge. Placed from the right by
            // mistake, it is at the right edge. Anywhere else it would not fit and be flipped back, which a popup window
            // with room beside the Main Window is not
            window.MouseMove(new Point(20, 100), RawInputModifiers.LeftMouseButton);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            try
            {
                var ghost = window.GetVisualDescendants().OfType<IconButton>().Single();
                Assert.InRange(MiddleOf(ghost, window), 0, 60);
            }
            finally
            {
                window.MouseUp(new Point(20, 100), MouseButton.Left);
                Dispatcher.UIThread.RunJobs();
                Assert.True(drag!.IsCompleted);
            }
        });
    });

    private static NavigableView ShowIn(TestMainWindow window, TabViewModel tab)
    {
        tab.ParentWindowContext.WindowSettings.ShowBottomBar.Value = false;
        tab.ParentWindowContext.WindowSettings.ShowHoverBar.Value = true;
        tab.Display(BitmapModel("a.jpg"));
        var nav = Assert.IsType<NavigableView>(ViewOf(tab));
        window.Width = 800;
        window.Height = 600;
        window.Content = nav;
        Settle(window);
        return nav;
    }

    internal static void Show(Control content, Action<Window> test)
    {
        var window = new Window { Width = 800, Height = 600, Content = content };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            test(window);
        }
        finally
        {
            window.Close();
        }
    }

    // Headless has no popup windows, so popups open in a popup overlay layer, as in RotationContextMenuTests
    private static VisualLayerManager WithPopups(Control content)
    {
        var layers = new VisualLayerManager { Child = content };
        EnablePopups(layers);
        return layers;
    }

    private static void EnablePopups(VisualLayerManager layers)
    {
        layers.EnableOverlayLayer = true;
        typeof(VisualLayerManager)
            .GetProperty("EnablePopupOverlayLayer", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(layers, true);
    }

    // The middle of the control across the window, from the left as it is seen
    internal static double MiddleOf(Control control, Visual window) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, 0), window)!.Value.X;

    // Whether the control is drawn as its mirror image
    private static bool IsMirrored(Visual visual, Visual window) => visual.TransformToVisual(window)!.Value.M11 < 0;

    // Whether the shape is of a button whose icon points somewhere, or of a scroll bar's or a submenu's arrow
    private static bool PointsSomewhere(Path shape) => shape.GetVisualAncestors().Any(static a =>
        a is IconButton { IsIconDirectional: true } or ScrollBar);

    private static bool IsItsOwnMirrorImage(Path shape)
    {
        const int steps = 32;
        var data = shape.Data!;
        var area = data.Bounds;
        var pen = shape.Stroke is null ? null : new Pen(shape.Stroke, shape.StrokeThickness);
        var different = 0;
        for (var row = 0; row < steps; row++)
        {
            for (var column = 0; column < steps / 2; column++)
            {
                if (IsDrawn(column, row) != IsDrawn(steps - 1 - column, row))
                {
                    different++;
                }
            }
        }

        // An edge can round differently at its two sides
        return different <= steps / 2 * steps / 50;

        bool IsDrawn(int column, int row)
        {
            var point = new Point(area.X + (column + 0.5) * area.Width / steps, area.Y + (row + 0.5) * area.Height / steps);
            return shape.Fill is not null && data.FillContains(point) || pen is not null && data.StrokeContains(pen, point);
        }
    }

    // What draws the button's icon: an image, or the shape inside a path icon
    private static IEnumerable<Visual> IconsOf(Button button) => button.GetVisualDescendants()
        .Where(static v => v is Image or Path && v.GetSelfAndVisualAncestors().TakeWhile(static a => a is not Button)
            .All(static a => a.IsVisible));

    private static object? Resource(string key) => Application.Current!.FindResource(key);

    private static int[] InkPerColumn(Window window)
    {
        using var frame = window.CaptureRenderedFrame()!;
        using var locked = frame.Lock();
        var ink = new int[locked.Size.Width];
        for (var y = 0; y < locked.Size.Height; y++)
        {
            for (var x = 0; x < locked.Size.Width; x++)
            {
                // Black on white, so any channel tells
                if ((Marshal.ReadInt32(locked.Address, y * locked.RowBytes + x * 4) & 0xFF) < 128)
                {
                    ink[x]++;
                }
            }
        }

        return ink;
    }
}
