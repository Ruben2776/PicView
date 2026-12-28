using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using PicView.Avalonia.DragAndDrop;
using PicView.Avalonia.Views.Main;
using PicView.Avalonia.Views.UC.Decorations;
using PicView.Core.Gallery;
using PicView.Core.ViewModels;
using PicView.Tests.UI;
using static PicView.Tests.Gallery.ShownGalleryHarness;

namespace PicView.Tests.Gallery;

/// <summary>
/// When a left press on a Gallery Item opens its image, and when it starts a Gallery Item Drag instead.
/// </summary>
[Collection("Sequential")]
public sealed class GalleryItemDragTests : IDisposable
{
    private readonly ShownGalleryHarness _harness = new();

    public void Dispose() => _harness.Dispose();

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public Task DockedOrGrid_Press_OpensTheItemOnlyOnRelease(bool expanded) =>
        WithGalleryAsync(expanded, GalleryDisplayMode.Grid, async shown =>
        {
            var point = shown.CenterOf(1);

            shown.Window.MouseDown(point, MouseButton.Left);
            await SettleAsync();

            Assert.Equal(0, shown.Tab.NavigationIndex.Value);
            Assert.Equal(1, shown.Tab.Gallery.SelectedGalleryItemIndex.Value);
            Assert.Equal(expanded, shown.Tab.Gallery.IsGalleryExpanded.Value);

            shown.Window.MouseUp(point, MouseButton.Left);

            await TabViewsHarness.WaitUntilAsync(() => shown.Tab.NavigationIndex.Value == 1);
            Assert.Equal(-1, shown.Tab.Gallery.SelectedGalleryItemIndex.Value);
            Assert.False(shown.Tab.Gallery.IsGalleryExpanded.Value);
            Assert.Empty(shown.Dragger.Drags);
        });

    [AvaloniaTheory]
    [InlineData(GalleryDisplayMode.Masonry)]
    [InlineData(GalleryDisplayMode.Rows)]
    public Task MasonryOrRows_Press_OpensTheItemAtOnce(GalleryDisplayMode displayMode) =>
        WithGalleryAsync(expanded: true, displayMode, async shown =>
        {
            shown.Window.MouseDown(shown.CenterOf(1), MouseButton.Left);

            await TabViewsHarness.WaitUntilAsync(() => shown.Tab.NavigationIndex.Value == 1);
        });

    [AvaloniaTheory]
    [InlineData(GalleryDisplayMode.Masonry)]
    [InlineData(GalleryDisplayMode.Rows)]
    public Task MasonryOrRows_Drag_DragsNoFile(GalleryDisplayMode displayMode) =>
        WithGalleryAsync(expanded: true, displayMode, async shown =>
        {
            await shown.DragAsync(1, new Vector(30, 0));

            Assert.Empty(shown.Dragger.Drags);
        });

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public Task DockedOrGrid_PressMovedFarEnough_DragsTheFileAndOpensNothing(bool expanded) =>
        WithGalleryAsync(expanded, GalleryDisplayMode.Grid, async shown =>
        {
            await shown.DragAsync(1, new Vector(6, 0));

            Assert.Equal(shown.Files[1].FullName, Assert.Single(shown.Dragger.Drags).Path);
            Assert.Equal(0, shown.Tab.NavigationIndex.Value);
            Assert.Equal(expanded, shown.Tab.Gallery.IsGalleryExpanded.Value);
            // The highlight of the press goes with the drag
            Assert.Equal(-1, shown.Tab.Gallery.SelectedGalleryItemIndex.Value);
        });

    [AvaloniaFact]
    public Task PressMovedLittle_IsStillAClick() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, async shown =>
        {
            await shown.DragAsync(1, new Vector(3, 0));

            await TabViewsHarness.WaitUntilAsync(() => shown.Tab.NavigationIndex.Value == 1);
            Assert.Empty(shown.Dragger.Drags);
        });

    [AvaloniaFact]
    public Task KeyHeldAtThePress_DragsNoFile() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, async shown =>
        {
            await shown.DragAsync(1, new Vector(30, 0), RawInputModifiers.Control);

            Assert.Empty(shown.Dragger.Drags);
        });

    [AvaloniaFact]
    public Task RightButton_DragsNoFile() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, async shown =>
        {
            var from = shown.CenterOf(1);
            shown.Window.MouseDown(from, MouseButton.Right);
            shown.Window.MouseMove(from + new Vector(30, 0), RawInputModifiers.RightMouseButton);
            await SettleAsync();

            Assert.Empty(shown.Dragger.Drags);
        });

    [AvaloniaFact]
    public Task TouchDrag_DragsNoFile() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, async shown =>
        {
            var from = shown.CenterOf(1);
            var item = shown.ItemAt(1);
            var touch = new Pointer(7, PointerType.Touch, isPrimary: true);

            item.RaiseEvent(new PointerPressedEventArgs(item, touch, shown.Window, from, 0,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed),
                KeyModifiers.None));
            item.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, item, touch, shown.Window,
                from + new Vector(30, 0), 0,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other),
                KeyModifiers.None));
            await SettleAsync();

            Assert.Empty(shown.Dragger.Drags);
        });

    [AvaloniaFact]
    public Task FileGone_DragsNothing() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, async shown =>
        {
            shown.Files[1].Delete();

            await shown.DragAsync(1, new Vector(30, 0));

            Assert.Empty(shown.Dragger.Drags);
            Assert.Equal(0, shown.Tab.NavigationIndex.Value);
        });

    [AvaloniaFact]
    public Task Drag_CarriesTheItemsImage() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, async shown =>
        {
            ((GalleryItemViewModel)shown.ItemAt(1).DataContext!).Image.Value = new WriteableBitmap(
                new PixelSize(100, 50), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
            await SettleAsync();

            await shown.DragAsync(1, new Vector(30, 0));

            var image = Assert.Single(shown.Dragger.Drags).Image;
            Assert.NotNull(image);
            Assert.Equal((100, 50), (image.Width, image.Height));
        });

    // A quarter from the left and three quarters down, as the item shows its image
    [AvaloniaFact]
    public Task Drag_HoldsTheImageWhereItWasPressed() =>
        WithGalleryAsync(expanded: true, GalleryDisplayMode.Grid, async shown =>
        {
            ((GalleryItemViewModel)shown.ItemAt(1).DataContext!).Image.Value = new WriteableBitmap(
                new PixelSize(200, 200), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
            await SettleAsync();
            shown.Window.UpdateLayout();
            var thumbnail = shown.ItemAt(1).GalleryImage;
            var from = thumbnail.TranslatePoint(
                new Point(thumbnail.Bounds.Width / 4, thumbnail.Bounds.Height * 3 / 4), shown.Window)!.Value;

            await shown.DragAsync(from, new Vector(30, 0));

            var image = Assert.Single(shown.Dragger.Drags).Image!;
            Assert.InRange(image.HotSpotX, 48, 52);
            Assert.InRange(image.HotSpotY, 148, 152);
        });

    // A control that takes drops, as the main view and Batch Resize have
    [AvaloniaFact]
    public Task DragOverOwnWindow_IsRefused_OnlyWhileTheItemIsDragged() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, async shown =>
        {
            var root = (Control)shown.Window.Content!;
            DragDrop.SetAllowDrop(root, true);
            var effects = DragDropEffects.Link;
            shown.Window.AddHandler(DragDrop.DragOverEvent, (_, e) => effects = e.DragEffects);
            var over = shown.CenterOf(0);
            var end = shown.Dragger.HoldNext();

            await shown.DragAsync(1, new Vector(30, 0));
            shown.Window.DragDrop(over, RawDragEventType.DragEnter, new DataTransfer(), DragDropEffects.Copy);
            shown.Window.DragDrop(over, RawDragEventType.DragOver, new DataTransfer(), DragDropEffects.Copy);

            Assert.Equal(DragDropEffects.None, effects);
            end.SetResult();
            await TabViewsHarness.WaitUntilAsync(() => !GalleryItemDrag.IsRunning);

            shown.Window.DragDrop(over, RawDragEventType.DragOver, new DataTransfer(), DragDropEffects.Copy);

            Assert.Equal(DragDropEffects.Copy, effects);
        });

    // Its files would open in the window, and its image cover it, for any other drag
    [AvaloniaFact]
    public Task DragOntoAMainWindow_OpensAndShowsNothing() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, async shown =>
        {
            var file = await shown.Window.StorageProvider.TryGetFileFromPathAsync(shown.Files[2].FullName);
            var transfer = new DataTransfer();
            transfer.Add(DataTransferItem.CreateFile(file!));
            var end = shown.Dragger.HoldNext();
            await shown.DragAsync(1, new Vector(30, 0));
            var target = new MainView { DataContext = shown.Window.DataContext };
            shown.Window.Content = target;
            TabViewsHarness.Settle(shown.Window);
            var tabs = shown.Tab.ParentWindowContext.WindowTabs;
            var over = new Point(shown.Window.Bounds.Width / 2, shown.Window.Bounds.Height / 2);

            shown.Window.DragDrop(over, RawDragEventType.DragEnter, transfer, DragDropEffects.Copy);
            await SettleAsync();

            Assert.DoesNotContain(target.MainPanel.Children, static child => child is DragDropView);

            shown.Window.DragDrop(over, RawDragEventType.Drop, transfer, DragDropEffects.Copy);
            await SettleAsync();

            Assert.Equal(0, shown.Tab.NavigationIndex.Value);
            Assert.Same(shown.Tab, Assert.Single(tabs.Tabs.Value));
            end.SetResult();
            await TabViewsHarness.WaitUntilAsync(() => !GalleryItemDrag.IsRunning);
        });

    [AvaloniaFact]
    public Task Drag_WithoutAThumbnailYet_HasNoImage() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, async shown =>
        {
            await shown.DragAsync(1, new Vector(30, 0));

            Assert.Null(Assert.Single(shown.Dragger.Drags).Image);
        });

    [AvaloniaFact]
    public Task IsRunning_OnlyWhileTheDragLasts() =>
        WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, async shown =>
        {
            Assert.False(GalleryItemDrag.IsRunning);
            var end = shown.Dragger.HoldNext();

            var from = shown.CenterOf(1);
            shown.Window.MouseDown(from, MouseButton.Left);
            shown.Window.MouseMove(from + new Vector(30, 0), RawInputModifiers.LeftMouseButton);
            await SettleAsync();

            Assert.True(GalleryItemDrag.IsRunning);
            end.SetResult();
            await TabViewsHarness.WaitUntilAsync(() => !GalleryItemDrag.IsRunning);
        });

    [AvaloniaTheory]
    [InlineData(false, GalleryDisplayMode.Grid)]
    [InlineData(true, GalleryDisplayMode.Grid)]
    [InlineData(true, GalleryDisplayMode.Masonry)]
    [InlineData(true, GalleryDisplayMode.Rows)]
    public Task NoDragging_Press_OpensTheItemAtOnce(bool expanded, GalleryDisplayMode displayMode)
    {
        Settings.Gallery.GalleryMouseBehavior = GalleryMouseBehavior.NoDragging;
        return WithGalleryAsync(expanded, displayMode, async shown =>
        {
            shown.Window.MouseDown(shown.CenterOf(1), MouseButton.Left);

            await TabViewsHarness.WaitUntilAsync(() => shown.Tab.NavigationIndex.Value == 1);
        });
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public Task NoDragging_PressMoved_DragsNoFile(bool expanded)
    {
        Settings.Gallery.GalleryMouseBehavior = GalleryMouseBehavior.NoDragging;
        return WithGalleryAsync(expanded, GalleryDisplayMode.Grid, async shown =>
        {
            await shown.DragAsync(1, new Vector(30, 0));

            Assert.Empty(shown.Dragger.Drags);
        });
    }

    // Such as Shift, which moves the window
    [AvaloniaFact]
    public Task NoDragging_KeyHeldAtThePress_OpensOnRelease()
    {
        Settings.Gallery.GalleryMouseBehavior = GalleryMouseBehavior.NoDragging;
        return WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, async shown =>
        {
            var point = shown.CenterOf(1);

            shown.Window.MouseDown(point, MouseButton.Left, RawInputModifiers.Control);
            await SettleAsync();

            Assert.Equal(0, shown.Tab.NavigationIndex.Value);

            shown.Window.MouseUp(point, MouseButton.Left, RawInputModifiers.Control);

            await TabViewsHarness.WaitUntilAsync(() => shown.Tab.NavigationIndex.Value == 1);
        });
    }

    [AvaloniaFact]
    public Task NoDragging_TouchPress_WaitsForTheRelease()
    {
        Settings.Gallery.GalleryMouseBehavior = GalleryMouseBehavior.NoDragging;
        return WithGalleryAsync(expanded: false, GalleryDisplayMode.Grid, async shown =>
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
    }

    private Task WithGalleryAsync(bool expanded, GalleryDisplayMode displayMode, Func<ShownGallery, Task> test) =>
        _harness.WithGalleryAsync(expanded, displayMode, test);
}
