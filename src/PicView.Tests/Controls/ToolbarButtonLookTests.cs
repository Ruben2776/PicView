using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.DragAndDrop;
using PicView.Avalonia.Views.UC.Buttons;
using PicView.Core.Config;
using PicView.Core.Localization;
using PicView.Core.Sizing;
using PicView.Core.ViewModels;
using static PicView.Tests.UI.TabViewsHarness;

namespace PicView.Tests.Controls;

/// <summary>
/// Compares each new toolbar button with the one it replaces, pixel by pixel, while both exist.
/// </summary>
[Collection("Sequential")]
public sealed class ToolbarButtonLookTests : IDisposable
{
    private static readonly Size WindowSize = new(120, 60);

    private static readonly string[] OrdinaryIds =
        [.. ToolbarButtonCatalog.Entries.Where(entry => !entry.HasOwnControl).Select(entry => entry.Id)];

    private readonly LanguageModel _previousLanguage = TranslationManager.Translation;
    private readonly ThemeVariant? _previousTheme = Application.Current?.RequestedThemeVariant;
    private readonly List<string> _differences = [];

    public ToolbarButtonLookTests()
    {
        SetDefaults();
        TranslationManager.LoadLanguage("en");
    }

    public void Dispose()
    {
        TranslationManager.Swap(_previousLanguage);
        Application.Current!.RequestedThemeVariant = _previousTheme;
    }

    [AvaloniaTheory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task EveryButton_IsTheOldOne(bool isDark, bool hasFile)
    {
        UseTheme(isDark);
        await WithWindowAsync(async (_, vm, tab) =>
        {
            if (hasFile)
            {
                OpenBetweenTwoFiles(tab);
            }

            var pairs = Array.ConvertAll(OrdinaryIds, id => new Pair(id, vm));
            await CompareAsync(vm, pairs, pair =>
            {
                CompareProperties(pair);
                return pair.Old.IsEnabled;
            });

            // Copy, Save and Recycle are each the icon of several buttons, and every other one has its own
            Assert.True(pairs.Select(pair => Convert.ToBase64String(pair.OldAtRest)).Distinct(StringComparer.Ordinal)
                .Count() >= 40, "The renderings do not show the icons");
        });
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TogglesOn_AreTheOldOnes(bool isDark)
    {
        UseTheme(isDark);
        await WithWindowAsync(async (_, vm, _) =>
        {
            vm.WindowSettings.IsTopMost.Value = true;
            vm.WindowSettings.IsLooping.Value = true;
            vm.WindowSettings.IsScrollingEnabled.Value = true;
            vm.WindowSettings.IsSideBySide.Value = true;
            vm.WindowModeState.Value = WindowModeState.Opening(autoFit: true);
            string[] toggles = ["TopMost", "AutoFit", "Looping", "Scroll", "SideBySide"];

            await CompareAsync(vm, Array.ConvertAll(toggles, id => new Pair(id, vm)), pair =>
            {
                CompareProperties(pair);
                Assert.True(((ToggleIconButton)pair.Old).IsOn, pair.Id);
                Assert.True(pair.New.IsOn, pair.Id);
                return true;
            });
        });
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FlipOfAFlippedImage_IsTheOldOne(bool isDark)
    {
        UseTheme(isDark);
        await WithWindowAsync(async (_, vm, tab) =>
        {
            OpenBetweenTwoFiles(tab);
            tab.Orientation.Flip();

            await CompareAsync(vm, [new Pair("Flip", vm)], pair =>
            {
                CompareProperties(pair);
                Assert.Equal("Unflip", ToolTip.GetTip(pair.New));
                return true;
            });
        });
    }

    // Task 6 has the bar leave the new buttons with text as they are, as it does the old ones
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EveryButton_SizedByTheBar_IsTheOldOne(bool isDark)
    {
        UseTheme(isDark);
        await WithWindowAsync(async (_, vm, tab) =>
        {
            OpenBetweenTwoFiles(tab);
            var pairs = Array.ConvertAll(OrdinaryIds, id => new Pair(id, vm));
            foreach (var pair in pairs)
            {
                foreach (var button in new Button[] { pair.Old, pair.New })
                {
                    if (pair.New.Entry.Text is null)
                    {
                        ResponsiveToolbarPanel.PrepareButton(button);
                    }

                    button.BorderThickness = new Thickness(1, 0, 1, 0);
                }
            }

            await CompareAsync(vm, pairs, pair =>
            {
                Assert.Equal((pair.Old.Width, pair.Old.MinWidth, pair.Old.MaxWidth, pair.Old.BorderThickness),
                    (pair.New.Width, pair.New.MinWidth, pair.New.MaxWidth, pair.New.BorderThickness));
                return pair.Old.IsEnabled;
            });
        });
    }

    [AvaloniaFact]
    public void EveryButton_RightClicked_OpensTheOldOnesMenu()
    {
        WithWindow((_, vm, _) =>
        {
            var panel = new WrapPanel();
            var window = new Window { Content = LayersAround(panel), DataContext = vm };
            window.Show();
            try
            {
                Assert.All(OrdinaryIds, id =>
                {
                    var old = ToolbarButtonDragDrop.CreateButton(id)!;
                    var button = ToolbarButtonFactory.Create(id)!;
                    panel.Children.AddRange([old, button]);

                    var expected = RightClick(old);
                    Assert.Same(expected, RightClick(button));
                });
            }
            finally
            {
                window.Close();
            }
        });

        static ContextMenu RightClick(Control button)
        {
            button.RaiseEvent(new ContextRequestedEventArgs());
            var menu = Assert.IsAssignableFrom<ContextMenu>(button.ContextMenu);
            Assert.True(menu.IsOpen);
            menu.Close();
            return menu;
        }

        // Headless has no popup windows, so the menus open in a popup overlay layer, as in BottomBarTests
        static VisualLayerManager LayersAround(Control content)
        {
            var layers = new VisualLayerManager { EnableOverlayLayer = true, Child = content };
            typeof(VisualLayerManager)
                .GetProperty("EnablePopupOverlayLayer", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(layers, true);
            return layers;
        }
    }

    // Before any button is made, as in the app: one made in the other theme is given its colors again by the switch,
    // which would hide a color it did not take at first
    private static void UseTheme(bool isDark) =>
        Application.Current!.RequestedThemeVariant = isDark ? ThemeVariant.Dark : ThemeVariant.Light;

    // An iterator with a file on each side, so the arrows are enabled both ways
    private static void OpenBetweenTwoFiles(TabViewModel tab)
    {
        tab.Display(BitmapModel("b.jpg"));
        tab.Initialize();
        tab.ImageIterator!.Initialize([new FileInfo("a.jpg"), new FileInfo("b.jpg"), new FileInfo("c.jpg")], 1);
    }

    /// <summary>
    /// Compares every pair at rest, hovered once its hover animation has ended, and at rest again.
    /// </summary>
    /// <param name="check">Checks a shown pair, and returns whether hovering changes how it looks.</param>
    private async Task CompareAsync(MainWindowViewModel vm, Pair[] pairs, Func<Pair, bool> check)
    {
        vm.Translation.UpdateLanguage();
        try
        {
            foreach (var pair in pairs)
            {
                pair.Show();
            }

            Dispatcher.UIThread.RunJobs();
            var reactsToHover = new bool[pairs.Length];
            for (var i = 0; i < pairs.Length; i++)
            {
                reactsToHover[i] = check(pairs[i]);
                pairs[i].OldAtRest = Compare(pairs[i], "at rest");
            }

            foreach (var pair in pairs)
            {
                pair.MoveMouseTo(new Point(WindowSize.Width / 2, WindowSize.Height / 2));
            }

            await WaitUntilAsync(() =>
            {
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Dispatcher.UIThread.RunJobs();
                return !Array.Exists(pairs, static pair => pair.IsAnimating);
            });
            for (var i = 0; i < pairs.Length; i++)
            {
                var pair = pairs[i];
                Assert.Equal((pair.Old.IsEnabled, pair.Old.IsEnabled), (pair.Old.IsPointerOver, pair.New.IsPointerOver));
                var hovered = Compare(pair, "hovered");
                Assert.True(reactsToHover[i] != hovered.AsSpan().SequenceEqual(pair.OldAtRest), $"{pair.Id} hovered");
            }

            foreach (var pair in pairs)
            {
                pair.MoveMouseTo(new Point(1, 1));
            }

            Dispatcher.UIThread.RunJobs();
            foreach (var pair in pairs)
            {
                Assert.Equal((false, false), (pair.Old.IsPointerOver, pair.New.IsPointerOver));
                Compare(pair, "after the pointer left");
            }
        }
        finally
        {
            foreach (var pair in pairs)
            {
                pair.Close();
            }
        }

        Assert.True(_differences.Count == 0, string.Join(Environment.NewLine, _differences));
    }

    private byte[] Compare(Pair pair, string state)
    {
        if (pair.Old.Bounds != pair.New.Bounds)
        {
            _differences.Add($"{pair.Id} {state}: {pair.Old.Bounds} became {pair.New.Bounds}");
        }

        var old = pair.RenderOld();
        var differing = old.Zip(pair.RenderNew()).Count(pixel => pixel.First != pixel.Second);
        if (differing > 0)
        {
            _differences.Add($"{pair.Id} {state}: {differing} of {old.Length} bytes differ");
        }

        return old;
    }

    private void CompareProperties(Pair pair)
    {
        var (id, old, button) = (pair.Id, pair.Old, pair.New);
        Assert.NotNull(old.Command);
        Assert.Same(old.Command, button.Command);
        Expect("CommandParameter", old.CommandParameter, button.CommandParameter);
        Expect("IsEnabled", old.IsEnabled, button.IsEnabled);
        Expect("IsTabStop", old.IsTabStop, button.IsTabStop);
        Expect("IsRepeatEnabled", old switch
        {
            IconButton iconButton => iconButton.IsRepeatEnabled,
            TextIconButton textIconButton => textIconButton.IsRepeatEnabled,
            _ => throw new InvalidOperationException(id)
        }, button.IsRepeatEnabled);
        Expect("ToolTip.HorizontalOffset", ToolTip.GetHorizontalOffset(old), ToolTip.GetHorizontalOffset(button));
        if (id is not ("GoogleMaps" or "BingMaps"))
        {
            Assert.NotNull(ToolTip.GetTip(old));
            Expect("ToolTip.Tip", ToolTip.GetTip(old), ToolTip.GetTip(button));
        }

        // The class that picks the navigation buttons' background is the only one the old buttons do not have
        IEnumerable<string> expected = ClassesOf(old);
        if (button.Entry.Menu is ToolbarMenu.Navigation)
        {
            expected = expected.Append("navigation");
        }

        Assert.Equal(expected, ClassesOf(button));

        void Expect(string name, object? expectedValue, object? actual)
        {
            if (!Equals(expectedValue, actual))
            {
                _differences.Add($"{id} {name}: {expectedValue} became {actual}");
            }
        }

        static IEnumerable<string> ClassesOf(Button button) =>
            button.Classes.Where(name => !name.StartsWith(':'));
    }

    /// <summary>
    /// An old button and its new one, each in a window of its own.
    /// </summary>
    private sealed class Pair
    {
        private readonly Window _oldWindow;
        private readonly Window _newWindow;

        public Pair(string id, MainWindowViewModel vm)
        {
            Id = id;
            Old = ToolbarButtonDragDrop.CreateButton(id)!;
            New = Assert.IsType<ToolbarButton>(ToolbarButtonFactory.Create(id));
            _oldWindow = WindowWith(Old);
            _newWindow = WindowWith(New);

            Window WindowWith(Button button) => new()
            {
                Width = WindowSize.Width,
                Height = WindowSize.Height,
                DataContext = vm,
                // A color neither theme has, so what is see-through shows
                Content = new Panel { Background = Brushes.SteelBlue, Children = { button } }
            };
        }

        public string Id { get; }
        public Button Old { get; }
        public ToolbarButton New { get; }
        public byte[] OldAtRest { get; set; } = [];

        public bool IsAnimating => IsAnimatingIn(Old) || IsAnimatingIn(New);

        public void Show()
        {
            _oldWindow.Show();
            _newWindow.Show();
        }

        public void MoveMouseTo(Point position)
        {
            _oldWindow.MouseMove(position);
            _newWindow.MouseMove(position);
        }

        public byte[] RenderOld() => Render(_oldWindow);

        public byte[] RenderNew() => Render(_newWindow);

        public void Close()
        {
            _oldWindow.Close();
            _newWindow.Close();
        }

        private static bool IsAnimatingIn(Button button)
        {
            var presenter = button.GetVisualDescendants().OfType<ContentPresenter>()
                .First(p => string.Equals(p.Name, "PART_ContentPresenter", StringComparison.Ordinal));
            return presenter.IsAnimating(ContentPresenter.BackgroundProperty) ||
                   presenter.IsAnimating(ContentPresenter.BorderBrushProperty) ||
                   presenter.IsAnimating(ContentPresenter.ForegroundProperty);
        }

        private static byte[] Render(Window window)
        {
            window.UpdateLayout();
            var size = new PixelSize((int)WindowSize.Width, (int)WindowSize.Height);
            using var bitmap = new RenderTargetBitmap(size, new Vector(96, 96));
            bitmap.Render((Visual)window.Content!);
            var stride = size.Width * 4;
            var pixels = new byte[stride * size.Height];
            var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try
            {
                bitmap.CopyPixels(new PixelRect(size), handle.AddrOfPinnedObject(), pixels.Length, stride);
            }
            finally
            {
                handle.Free();
            }

            return pixels;
        }
    }
}
