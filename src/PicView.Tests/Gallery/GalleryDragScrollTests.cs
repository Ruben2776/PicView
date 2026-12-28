using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.GestureRecognizers;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Gallery;
using PicView.Avalonia.Views.Gallery;
using PicView.Core.Gallery;
using PicView.Tests.UI;
using static PicView.Tests.Gallery.ShownGalleryHarness;

namespace PicView.Tests.Gallery;

/// <summary>
/// Drag to scroll: the left mouse button scrolls the gallery, which glides on when it is let go while moving, and only
/// a double-click opens an item.
/// </summary>
[Collection("Sequential")]
public sealed class GalleryDragScrollTests : IDisposable
{
    // Enough for the gallery to scroll, however it is shown
    private const int FileCount = 40;

    private readonly ShownGalleryHarness _harness = new();

    public GalleryDragScrollTests()
    {
        Settings.Gallery.GalleryMouseBehavior = GalleryMouseBehavior.DragToScroll;
    }

    public void Dispose() => _harness.Dispose();

    public static TheoryData<bool, GalleryDisplayMode> Everywhere => new()
    {
        { false, GalleryDisplayMode.Grid },
        { true, GalleryDisplayMode.Grid },
        { true, GalleryDisplayMode.Masonry },
        { true, GalleryDisplayMode.Rows }
    };

    [AvaloniaTheory]
    [MemberData(nameof(Everywhere))]
    public Task Drag_FollowsThePointer(bool expanded, GalleryDisplayMode displayMode) =>
        WithGalleryAsync(expanded, displayMode, async shown =>
        {
            var from = shown.CenterOf(1);

            shown.Window.MouseDown(from, MouseButton.Left);
            shown.Window.MouseMove(from + Along(expanded, -45), RawInputModifiers.LeftMouseButton);

            // The distance that starts the drag is not made up for
            Assert.Equal(40, OffsetOf(shown), 0.01);

            shown.Window.MouseMove(from + Along(expanded, -35), RawInputModifiers.LeftMouseButton);
            await SettleAsync();

            Assert.Equal(30, OffsetOf(shown), 0.01);
            Assert.Empty(shown.Dragger.Drags);
            Assert.Equal(0, shown.Tab.NavigationIndex.Value);
        });

    [AvaloniaFact]
    public Task Drag_FromAGap_Scrolls() =>
        WithGalleryAsync(expanded: true, GalleryDisplayMode.Grid, shown =>
        {
            var from = Middle(shown.CenterOf(0), shown.CenterOf(1));
            Assert.Null(HitAt(shown, from).FindAncestorOfType<GalleryItem>(includeSelf: true));

            shown.Window.MouseDown(from, MouseButton.Left);
            shown.Window.MouseMove(from + new Vector(0, -45), RawInputModifiers.LeftMouseButton);

            Assert.Equal(40, OffsetOf(shown), 0.01);
            return Task.CompletedTask;
        });

    // Its control is used for another item by then
    [AvaloniaFact]
    public Task Drag_PastThePressedItem_KeepsScrolling() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, shown =>
        {
            var from = shown.CenterOf(0);
            var far = from + new Vector(-1505, 0);

            shown.Window.MouseDown(from, MouseButton.Left);
            shown.Window.MouseMove(far, RawInputModifiers.LeftMouseButton);

            Assert.Equal(1500, OffsetOf(shown), 0.01);
            Assert.DoesNotContain(shown.Panel.RealizedItems, static item => item.Index == 0);

            shown.Window.MouseMove(far + new Vector(-100, 0), RawInputModifiers.LeftMouseButton);

            Assert.Equal(1600, OffsetOf(shown), 0.01);
            return Task.CompletedTask;
        });

    [AvaloniaFact]
    public Task Drag_TakesThePointerFromTheItem() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, shown =>
        {
            var lost = 0;
            shown.ItemAt(1).AddHandler(InputElement.PointerCaptureLostEvent, (_, _) => lost++,
                RoutingStrategies.Bubble | RoutingStrategies.Direct, handledEventsToo: true);
            var from = shown.CenterOf(1);

            shown.Window.MouseDown(from, MouseButton.Left);
            shown.Window.MouseMove(from + new Vector(-4, 0), RawInputModifiers.LeftMouseButton);
            Assert.Equal(0, lost);

            shown.Window.MouseMove(from + new Vector(-45, 0), RawInputModifiers.LeftMouseButton);

            Assert.True(lost > 0);
            return Task.CompletedTask;
        });

    [AvaloniaFact]
    public Task ClickOrDrag_LeavesTheHighlight() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, async shown =>
        {
            var highlight = shown.Tab.Gallery.SelectedGalleryItemIndex;
            highlight.Value = 2;
            var clicked = shown.CenterOf(1);

            shown.Window.MouseDown(clicked, MouseButton.Left);
            await SettleAsync();
            Assert.Equal(2, highlight.Value);

            shown.Window.MouseUp(clicked, MouseButton.Left);
            await SettleAsync();
            Assert.Equal(2, highlight.Value);

            await shown.DragAsync(3, new Vector(-45, 0));

            Assert.True(OffsetOf(shown) > 0);
            Assert.Equal(2, highlight.Value);
        });

    [AvaloniaTheory]
    [MemberData(nameof(Everywhere))]
    public Task SinglePress_OpensNothing(bool expanded, GalleryDisplayMode displayMode) =>
        WithGalleryAsync(expanded, displayMode, async shown =>
        {
            var opened = NoteOpenedItems(shown);
            var point = shown.CenterOf(1);

            shown.Window.MouseDown(point, MouseButton.Left);
            await SettleAsync();
            shown.Window.MouseUp(point, MouseButton.Left);
            await SettleAsync();

            Assert.Empty(opened);
            Assert.Equal(0, shown.Tab.NavigationIndex.Value);
            Assert.Equal(expanded, shown.Tab.Gallery.IsGalleryExpanded.Value);
        });

    [AvaloniaTheory]
    [MemberData(nameof(Everywhere))]
    public Task DoublePress_OpensOnTheSecondPress(bool expanded, GalleryDisplayMode displayMode) =>
        WithGalleryAsync(expanded, displayMode, async shown =>
        {
            var point = shown.CenterOf(1);

            shown.Window.MouseDown(point, MouseButton.Left);
            shown.Window.MouseUp(point, MouseButton.Left);
            shown.Window.MouseDown(point, MouseButton.Left);

            await TabViewsHarness.WaitUntilAsync(() => shown.Tab.NavigationIndex.Value == 1);
        });

    [AvaloniaFact]
    public Task DoublePress_AfterMovingThreePixels_Opens() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, async shown =>
        {
            var point = shown.CenterOf(1);

            shown.Window.MouseDown(point, MouseButton.Left);
            shown.Window.MouseMove(point + new Vector(-3, 0), RawInputModifiers.LeftMouseButton);
            shown.Window.MouseMove(point, RawInputModifiers.LeftMouseButton);
            shown.Window.MouseUp(point, MouseButton.Left);
            shown.Window.MouseDown(point, MouseButton.Left);

            await TabViewsHarness.WaitUntilAsync(() => shown.Tab.NavigationIndex.Value == 1);
        });

    [AvaloniaFact]
    public Task DoublePress_OnTwoItems_OpensNothing() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, async shown =>
        {
            var opened = NoteOpenedItems(shown);
            var mouse = new TimedMouse(shown);
            var point = shown.CenterOf(1);
            var toTheNextItem = shown.CenterOf(2).X - point.X;

            mouse.Press(point, 1000);
            mouse.Release(point, 1050);
            shown.Scroller.Offset = new Vector(toTheNextItem, 0);
            Render(shown);
            Assert.Same(shown.ItemAt(2), HitAt(shown, point).FindAncestorOfType<GalleryItem>(includeSelf: true));
            mouse.Press(point, 1150, clickCount: 2);
            await SettleAsync();

            Assert.Empty(opened);
            Assert.Equal(0, shown.Tab.NavigationIndex.Value);
        });

    [AvaloniaFact]
    public Task DoublePress_FirstOneScrolled_OpensNothing() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, async shown =>
        {
            var opened = NoteOpenedItems(shown);
            var mouse = new TimedMouse(shown);
            var point = shown.CenterOf(1);

            mouse.Press(point, 1000);
            mouse.Move(point + new Vector(-30, 0), 1010);
            mouse.Move(point, 1020);
            // Held still, so no glide is left for the second press to stop
            mouse.Release(point, 1080);
            Render(shown);
            Assert.False(Recognizer(shown).IsGliding);
            mouse.Press(point, 1150, clickCount: 2);
            await SettleAsync();

            Assert.Empty(opened);
            Assert.Equal(0, shown.Tab.NavigationIndex.Value);
        });

    // The gallery centers the item it opened, and the hand often still moves
    [AvaloniaFact]
    public Task SecondPress_HeldAndMoved_DoesNotScroll() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, async shown =>
        {
            var scrolls = 0;
            shown.Scroller.AddHandler(InputElement.ScrollGestureEvent, (_, _) => scrolls++, RoutingStrategies.Bubble,
                handledEventsToo: true);
            var mouse = new TimedMouse(shown);
            var point = shown.CenterOf(1);

            mouse.Press(point, 1000);
            mouse.Release(point, 1050);
            mouse.Press(point, 1150, clickCount: 2);
            mouse.Move(point + new Vector(-45, 0), 1160);
            mouse.Release(point + new Vector(-45, 0), 1170);

            Assert.Equal(0, scrolls);
            await TabViewsHarness.WaitUntilAsync(() => shown.Tab.NavigationIndex.Value == 1);

            // Only the held press is left out
            mouse.Press(point, 2000);
            mouse.Move(point + new Vector(-45, 0), 2010);

            Assert.Equal(1, scrolls);
        });

    [AvaloniaFact]
    public Task KeyHeldAtThePress_DoesNotScroll() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, async shown =>
        {
            await shown.DragAsync(1, new Vector(-45, 0), RawInputModifiers.Control);

            Assert.Equal(0, OffsetOf(shown));
        });

    [AvaloniaFact]
    public Task TouchTap_StillOpensOnRelease() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, async shown =>
        {
            var item = shown.ItemAt(1);
            var point = shown.CenterOf(1);
            var touch = new Pointer(7, PointerType.Touch, isPrimary: true);

            item.RaiseEvent(new PointerPressedEventArgs(item, touch, shown.Window, point, 0,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed),
                KeyModifiers.None));
            await SettleAsync();

            Assert.Equal(0, shown.Tab.NavigationIndex.Value);

            item.RaiseEvent(new PointerReleasedEventArgs(item, touch, shown.Window, point, 0,
                new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased),
                KeyModifiers.None, MouseButton.Left));

            await TabViewsHarness.WaitUntilAsync(() => shown.Tab.NavigationIndex.Value == 1);
        });

    [AvaloniaTheory]
    [InlineData(GalleryMouseBehavior.DragImage)]
    [InlineData(GalleryMouseBehavior.NoDragging)]
    public Task OtherBehaviors_Drag_DoesNotScroll(GalleryMouseBehavior behavior)
    {
        Settings.Gallery.GalleryMouseBehavior = behavior;
        return WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, async shown =>
        {
            await shown.DragAsync(1, new Vector(-45, 0));

            Assert.Equal(0, OffsetOf(shown));
        });
    }

    // Avalonia sends a move, not a release, while another button is held
    [AvaloniaFact]
    public Task LeftReleasedWhileRightIsHeld_EndsTheDrag() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, shown =>
        {
            var from = shown.CenterOf(1);
            var to = from + new Vector(-45, 0);
            shown.Window.MouseDown(from, MouseButton.Left);
            shown.Window.MouseMove(to, RawInputModifiers.LeftMouseButton);
            shown.Window.MouseDown(to, MouseButton.Right,
                RawInputModifiers.LeftMouseButton | RawInputModifiers.RightMouseButton);

            shown.Window.MouseUp(to, MouseButton.Left, RawInputModifiers.RightMouseButton);
            shown.Window.MouseMove(to + new Vector(-50, 0), RawInputModifiers.RightMouseButton);

            Assert.Equal(40, OffsetOf(shown), 0.01);
            Assert.False(Recognizer(shown).IsGliding);
            return Task.CompletedTask;
        });

    [AvaloniaFact]
    public Task DragScrollHoldingChanged_TellsWhenADragStartsAndEnds() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, shown =>
        {
            var told = new List<bool>();
            shown.Viewer.DragScrollHoldingChanged += told.Add;
            var mouse = new TimedMouse(shown);
            var from = shown.CenterOf(1);

            // A click is no drag
            mouse.Press(from, 1000);
            mouse.Release(from, 1050);
            Assert.Empty(told);

            mouse.Press(from, 2000);
            mouse.Move(from + new Vector(-45, 0), 2010);
            mouse.Move(from + new Vector(-60, 0), 2020);
            Assert.Equal([true], told);

            mouse.Release(from + new Vector(-60, 0), 2025);
            Assert.Equal([true, false], told);
            return Task.CompletedTask;
        });

    [AvaloniaFact]
    public Task Release_WhileMoving_GlidesOn() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, shown =>
        {
            var frames = new TestFrames(shown);

            Flick(shown, new Vector(-20, 0));

            Assert.True(Recognizer(shown).IsGliding);
            var released = OffsetOf(shown);
            frames.Run(0);
            Assert.Equal(released, OffsetOf(shown));

            // Let go at 20 px per 10 ms
            frames.Run(0.1);
            Assert.Equal(released + new GalleryGlide(new Vector(2000, 0)).DistanceAt(0.1).X, OffsetOf(shown), 0.01);
            Assert.True(Recognizer(shown).IsGliding);

            var gliding = OffsetOf(shown);
            frames.Run(10);
            Assert.True(OffsetOf(shown) > gliding);
            Assert.False(Recognizer(shown).IsGliding);
            return Task.CompletedTask;
        });

    [AvaloniaFact]
    public Task Release_GalleryAnimationDisabled_StillGlides()
    {
        Settings.Animation.DisableGalleryAnimation = true;
        return WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, shown =>
        {
            _ = new TestFrames(shown);

            Flick(shown, new Vector(-20, 0));

            Assert.True(Recognizer(shown).IsGliding);
            return Task.CompletedTask;
        });
    }

    [AvaloniaFact]
    public Task Release_WhileMoving_GlidesOnTheWindowsOwnFrames() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, async shown =>
        {
            Flick(shown, new Vector(-20, 0));
            var released = OffsetOf(shown);

            await TabViewsHarness.WaitUntilAsync(() =>
            {
                Render(shown);
                return OffsetOf(shown) > released + 10;
            });
        });

    [AvaloniaFact]
    public Task Release_AfterHoldingStill_StaysThere() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, shown =>
        {
            _ = new TestFrames(shown);

            Flick(shown, new Vector(-20, 0), rest: 60);

            Assert.Equal(55, OffsetOf(shown), 0.01);
            Assert.False(Recognizer(shown).IsGliding);
            return Task.CompletedTask;
        });

    // As when an image was meant to be dragged out: the next click must not go to stopping a glide no one can see
    [AvaloniaTheory]
    [InlineData(0)]
    // Fast enough as a whole, but not along the gallery
    [InlineData(-0.3)]
    public Task Release_WhileMovingAcrossTheGallery_DoesNotGlide(double along) =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, shown =>
        {
            _ = new TestFrames(shown);

            Flick(shown, new Vector(along, -20));

            Assert.False(Recognizer(shown).IsGliding);
            return Task.CompletedTask;
        });

    [AvaloniaFact]
    public Task CaptureLost_WhileDragging_EndsTheDragWithoutAGlide() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, shown =>
        {
            var told = new List<bool>();
            shown.Viewer.DragScrollHoldingChanged += told.Add;
            var mouse = new TimedMouse(shown);
            var from = shown.CenterOf(1);
            mouse.Press(from, 1000);
            mouse.Move(from + new Vector(-20, 0), 1010);
            mouse.Move(from + new Vector(-40, 0), 1020);

            mouse.LoseCapture();

            Assert.Equal([true, false], told);
            Assert.False(Recognizer(shown).IsGliding);
            return Task.CompletedTask;
        });

    [AvaloniaFact]
    public Task Press_WhileGliding_StopsItAndIsNoClick() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, async shown =>
        {
            StartGlide(shown);
            var opened = NoteOpenedItems(shown);
            var index = IndexNearTheMiddle(shown);
            var point = shown.CenterOf(index);
            var mouse = new TimedMouse(shown);

            mouse.Press(point, 2000);
            Assert.False(Recognizer(shown).IsGliding);
            mouse.Release(point, 2050);
            mouse.Press(point, 2150, clickCount: 2);
            mouse.Release(point, 2200);
            await SettleAsync();

            Assert.Empty(opened);
            Assert.Equal(0, shown.Tab.NavigationIndex.Value);

            mouse.Press(point, 2300, clickCount: 3);

            await TabViewsHarness.WaitUntilAsync(() => shown.Tab.NavigationIndex.Value == index);
        });

    [AvaloniaFact]
    public Task RightPress_WhileGliding_StopsTheGlide() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, shown =>
        {
            StartGlide(shown);

            shown.Window.MouseDown(MiddleOf(shown), MouseButton.Right);

            Assert.False(Recognizer(shown).IsGliding);
            return Task.CompletedTask;
        });

    [AvaloniaFact]
    public Task CurrentItemChanged_WhileGliding_StopsTheGlide() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, async shown =>
        {
            var frames = StartGlide(shown);

            shown.Tab.NavigationIndex.Value = 20;
            await SettleAsync();
            Render(shown);

            Assert.False(Recognizer(shown).IsGliding);
            Assert.Equal(MiddleOf(shown).X, shown.CenterOf(20).X, 1.0);

            // The frame the glide had asked for already
            var centered = OffsetOf(shown);
            frames.Run(0.2);
            Assert.Equal(centered, OffsetOf(shown));
        });

    [AvaloniaFact]
    public Task Wheel_WhileGliding_StopsTheGlide() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, shown =>
        {
            var frames = StartGlide(shown);
            var before = OffsetOf(shown);

            shown.Window.MouseWheel(MiddleOf(shown), new Vector(0, -1));

            Assert.False(Recognizer(shown).IsGliding);
            var scrolled = OffsetOf(shown);
            Assert.True(scrolled > before);
            frames.Run(0.2);
            Assert.Equal(scrolled, OffsetOf(shown));
            return Task.CompletedTask;
        });

    [AvaloniaFact]
    public Task ScrollItemIntoView_WhileGliding_StopsTheGlide() =>
        WithGalleryAsync(expanded: true, GalleryDisplayMode.Grid, shown =>
        {
            _ = new TestFrames(shown);
            Flick(shown, new Vector(0, -20));
            Assert.True(Recognizer(shown).IsGliding);

            shown.Viewer.ScrollItemIntoView(0);

            Assert.False(Recognizer(shown).IsGliding);
            return Task.CompletedTask;
        });

    [AvaloniaFact]
    public Task Detached_WhileGliding_StopsTheGlide() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, shown =>
        {
            StartGlide(shown);

            shown.Window.Content = null;

            Assert.False(Recognizer(shown).IsGliding);
            return Task.CompletedTask;
        });

    [AvaloniaFact]
    public Task Glide_AtTheEnd_Ends() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, shown =>
        {
            var frames = new TestFrames(shown);
            var end = shown.Scroller.Extent.Width - shown.Scroller.Viewport.Width;
            shown.Scroller.Offset = new Vector(end - 100, 0);
            Render(shown);

            Flick(shown, new Vector(-20, 0));
            frames.Run(0);
            frames.Run(0.1);

            // It moved to the end on this frame
            Assert.Equal(end, OffsetOf(shown), 0.01);
            Assert.True(Recognizer(shown).IsGliding);

            frames.Run(0.2);

            Assert.False(Recognizer(shown).IsGliding);
            return Task.CompletedTask;
        });

    private Task WithGalleryAsync(bool expanded, GalleryDisplayMode displayMode, Func<ShownGallery, Task> test) =>
        _harness.WithGalleryAsync(expanded, displayMode, test, FileCount);

    private static GalleryDragScrollRecognizer Recognizer(ShownGallery shown) => shown.Viewer.DragScroll!;

    // The Expanded Gallery scrolls down, the strip at the bottom sideways
    private static Vector Along(bool expanded, double distance) =>
        expanded ? new Vector(0, distance) : new Vector(distance, 0);

    // It only scrolls one way, so the other one is 0
    private static double OffsetOf(ShownGallery shown) => shown.Scroller.Offset.X + shown.Scroller.Offset.Y;

    private static Point Middle(Point one, Point other) => new((one.X + other.X) / 2, (one.Y + other.Y) / 2);

    private static Point MiddleOf(ShownGallery shown) =>
        shown.Scroller.TranslatePoint(new Point(shown.Scroller.Bounds.Width / 2, shown.Scroller.Bounds.Height / 2),
            shown.Window)!.Value;

    private static Visual HitAt(ShownGallery shown, Point point) =>
        Assert.IsType<Visual>(shown.Window.InputHitTest(point), exactMatch: false);

    /// <summary>
    /// The items opened from now on. Opening one sets the highlight at once, while the image comes at a time of its own,
    /// so a test that nothing opened can't go by the image alone.
    /// </summary>
    private static List<int> NoteOpenedItems(ShownGallery shown)
    {
        var opened = new List<int>();
        shown.Viewer.PropertyChanged += (_, e) =>
        {
            if (e.Property == NavigateAbleItemsViewer.SelectedItemIndexProperty && e.NewValue is int index and >= 0)
            {
                opened.Add(index);
            }
        };
        return opened;
    }

    private static int IndexNearTheMiddle(ShownGallery shown)
    {
        var middle = MiddleOf(shown);
        return shown.Panel.RealizedItems.MinBy(item => Math.Abs(shown.CenterOf(item.Index).X - middle.X)).Index;
    }

    // Lays out and draws, so the items are found where they were scrolled to. A frame that is still being drawn holds
    // the next one back, so it goes on until none is left, as Avalonia's own input helpers do
    private static void Render(ShownGallery shown)
    {
        for (var i = 0; i < 10; i++)
        {
            TabViewsHarness.Settle(shown.Window);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            if (!Dispatcher.UIThread.HasJobsWithPriority(DispatcherPriority.SystemIdle))
            {
                return;
            }
        }
    }

    /// <summary>
    /// Three moves 10 ms apart, then the release.
    /// </summary>
    /// <param name="shown">The gallery to flick, from its middle.</param>
    /// <param name="step">How far each move goes.</param>
    /// <param name="rest">The milliseconds from the last move to the release.</param>
    private static void Flick(ShownGallery shown, Vector step, ulong rest = 0)
    {
        var mouse = new TimedMouse(shown);
        var from = MiddleOf(shown);
        mouse.Press(from, 1000);
        mouse.Move(from + step, 1010);
        mouse.Move(from + step * 2, 1020);
        mouse.Move(from + step * 3, 1030);
        mouse.Release(from + step * 3, 1030 + rest);
    }

    /// <summary>
    /// Flicks the docked gallery and lets it glide for 50 ms.
    /// </summary>
    private static TestFrames StartGlide(ShownGallery shown)
    {
        var frames = new TestFrames(shown);
        Flick(shown, new Vector(-20, 0));
        frames.Run(0);
        frames.Run(0.05);
        Render(shown);
        Assert.True(Recognizer(shown).IsGliding);
        return frames;
    }

    /// <summary>
    /// The frames of a glide, which run when the test says so and at the time it says.
    /// </summary>
    private sealed class TestFrames
    {
        private Action<TimeSpan>? _next;

        public TestFrames(ShownGallery shown)
        {
            Recognizer(shown).FrameRequester = next =>
            {
                Assert.Null(_next);
                _next = next;
            };
        }

        public void Run(double seconds)
        {
            var next = _next;
            _next = null;
            next?.Invoke(TimeSpan.FromSeconds(seconds));
        }
    }

    /// <summary>
    /// A left mouse button whose events carry the time and click count the test gives them, so the speed of a drag
    /// doesn't depend on that of the machine. They go where Avalonia's mouse sends them: to what was pressed, and only
    /// to the recognizer once that has taken the pointer.
    /// </summary>
    private sealed class TimedMouse(ShownGallery shown)
    {
        private readonly Pointer _pointer = new(Pointer.GetNextFreeId(), PointerType.Mouse, isPrimary: true);
        private InputElement? _pressed;

        public void Press(Point at, ulong time, int clickCount = 1)
        {
            _pressed = Assert.IsType<InputElement>(HitAt(shown, at), exactMatch: false);
            _pointer.Capture(_pressed);
            _pressed.RaiseEvent(new PointerPressedEventArgs(_pressed, _pointer, shown.Window, at, time,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed),
                KeyModifiers.None, clickCount));
        }

        public void Move(Point to, ulong time)
        {
            var e = new PointerEventArgs(InputElement.PointerMovedEvent, _pressed, _pointer, shown.Window, to, time,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other),
                KeyModifiers.None);
            if (_pointer.Captured is { } captured)
            {
                captured.RaiseEvent(e);
            }
            else
            {
                PointerMovedInternal(Recognizer(shown), e);
            }
        }

        public void Release(Point at, ulong time)
        {
            var e = new PointerReleasedEventArgs(_pressed!, _pointer, shown.Window, at, time,
                new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased),
                KeyModifiers.None, MouseButton.Left);
            if (_pointer.Captured is { } captured)
            {
                captured.RaiseEvent(e);
            }
            else
            {
                PointerReleasedInternal(Recognizer(shown), e);
            }

            LoseCapture();
        }

        // Follows every release too
        public void LoseCapture() => _pointer.Capture(null);

        // Internal methods of Avalonia 12.2.2, which an update can rename or remove, and then these tests break
        [UnsafeAccessor(UnsafeAccessorKind.Method)]
        private static extern void PointerMovedInternal(GestureRecognizer recognizer, PointerEventArgs e);

        [UnsafeAccessor(UnsafeAccessorKind.Method)]
        private static extern void PointerReleasedInternal(GestureRecognizer recognizer, PointerReleasedEventArgs e);
    }
}
