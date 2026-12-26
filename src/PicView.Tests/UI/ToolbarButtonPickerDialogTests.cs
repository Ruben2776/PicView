using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PicView.Avalonia.Views.UC.Buttons;
using PicView.Avalonia.Views.UC.PopUps;
using PicView.Core.Config;
using PicView.Core.Localization;
using PicView.Tests.WindowBehavior;
using R3;
using static PicView.Tests.UI.TabViewsHarness;
using BottomBar = PicView.Avalonia.Views.Components.BottomBar;

namespace PicView.Tests.UI;

/// <summary>
/// The toolbar button picker lists the buttons its window's bottom bar does not show, and edits the bar while open.
/// </summary>
[Collection("Sequential")]
public class ToolbarButtonPickerDialogTests
{
    public ToolbarButtonPickerDialogTests()
    {
        ObservableSystem.DefaultFrameProvider = new MockFrameProvider();
        SetDefaults();
    }

    private static string? ItemId(Control item) =>
        item is StackPanel { Children: [Button button, ..] } ? ToolbarButtonFactory.GetId(button) : null;

    private static string PrintLabel() =>
        ToolbarButtonCatalog.Find(ToolbarButtonIds.Print)!.Label(TranslationManager.Translation)!;

    private static string[] ListedButtonIds(ToolbarButtonPickerDialog picker, bool visibleOnly = false) =>
        picker.ButtonPickerPanel.Children.Where(item => !visibleOnly || item.IsHitTestVisible)
            .Select(ItemId).OfType<string>().ToArray();

    private static void RemoveListedButton(ToolbarButtonPickerDialog picker, string id)
    {
        var items = picker.ButtonPickerPanel.Children;
        items.Remove(Assert.Single(items, item => string.Equals(ItemId(item), id, StringComparison.Ordinal)));
    }

    private static BottomBar BarOf(TestMainWindow window) => window.SharedBottomBar ??= new BottomBar();

    private static (ToolbarButtonPickerDialog Picker, Panel Host) Open(TestMainWindow window)
    {
        var host = window.UIHelper.GetMainView?.MainPanel ?? window.GetVisualDescendants().OfType<Panel>().First();
        var picker = new ToolbarButtonPickerDialog();
        host.Children.Add(picker);
        Settle(window);
        return (picker, host);
    }

    [AvaloniaFact]
    public void Attach_ListsOnlyButtonsNotOnBar() => WithWindow((window, _, _) =>
    {
        var bar = BarOf(window);

        var (picker, _) = Open(window);

        Assert.Equal(ToolbarButtonIds.NotShown(bar.Controller.ShownButtonIds), ListedButtonIds(picker));
        Assert.Equal(ToolbarButtonIds.NotShown(ToolbarButtonIds.Default), ListedButtonIds(picker));
    });

    [AvaloniaFact]
    public void Attach_TurnsOnEditing_DetachTurnsItOff() => WithWindow((window, _, _) =>
    {
        var bar = BarOf(window);

        var (picker, host) = Open(window);
        Assert.True(bar.Controller.IsEditingButtons);

        host.Children.Remove(picker);
        Assert.False(bar.Controller.IsEditingButtons);
    });

    [AvaloniaFact]
    public void Opened_PulsesTheBottomBar_OnlyOnceTheAnimationEnds() => WithWindow((window, _, _) =>
    {
        var bar = BarOf(window);
        var opened = false;

        var (picker, _) = Open(window);
        picker.Opened += (_, _) => opened = true;
        Assert.DoesNotContain("searchPulse", (IEnumerable<string>)bar.MainBottomBorder.Classes);

        // The opening animation runs on the render timer's clock
        for (var i = 0; i < 100 && !opened; i++)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }

        Assert.True(opened);
        Assert.Contains("searchPulse", (IEnumerable<string>)bar.MainBottomBorder.Classes);
    });

    [AvaloniaFact]
    public void AddListedButton_GoesBackToItsAllOrderPlace() => WithWindow((window, _, _) =>
    {
        BarOf(window);
        var (picker, _) = Open(window);
        var listed = ListedButtonIds(picker);

        RemoveListedButton(picker, ToolbarButtonIds.SmallPrevious);
        Assert.DoesNotContain(ToolbarButtonIds.SmallPrevious, ListedButtonIds(picker));
        picker.Controller.AddListedButton(ToolbarButtonIds.SmallPrevious);

        Assert.Equal(listed, ListedButtonIds(picker));
    });

    [AvaloniaFact]
    public void AddListedButton_AlreadyListed_NoDuplicate() => WithWindow((window, _, _) =>
    {
        BarOf(window);
        var (picker, _) = Open(window);
        var listed = ListedButtonIds(picker);

        picker.Controller.AddListedButton(ToolbarButtonIds.Crop);

        Assert.Equal(listed, ListedButtonIds(picker));
    });

    [AvaloniaFact]
    public void ShowDropPreview_ShownButton_AddsPreviewThatIsNotListed() => WithWindow((window, _, _) =>
    {
        BarOf(window);
        var (picker, _) = Open(window);
        var listed = ListedButtonIds(picker);
        var count = picker.ButtonPickerPanel.Children.Count;

        picker.Controller.ShowDropPreview(ToolbarButtonIds.Settings);

        Assert.Equal(count + 1, picker.ButtonPickerPanel.Children.Count);
        Assert.Equal(listed, ListedButtonIds(picker));

        picker.Controller.HideDropPreview();

        Assert.Equal(count, picker.ButtonPickerPanel.Children.Count);
        Assert.Equal(listed, ListedButtonIds(picker));
    });

    [AvaloniaFact]
    public void Attach_AfterBarRemovedButton_ListsIt() => WithWindow((window, _, _) =>
    {
        BarOf(window).Controller.RemoveToolbarButton(ToolbarButtonIds.Flip);

        var (picker, _) = Open(window);

        Assert.Contains(ToolbarButtonIds.Flip, ListedButtonIds(picker));
    });

    [AvaloniaFact]
    public void ResetToDefault_RestoresBarAndRelists() => WithWindow((window, _, _) =>
    {
        var bar = BarOf(window);
        var (picker, _) = Open(window);
        bar.Controller.RemoveToolbarButton(ToolbarButtonIds.Flip);
        picker.Controller.AddListedButton(ToolbarButtonIds.Flip);
        RemoveListedButton(picker, ToolbarButtonIds.Print);

        picker.Controller.ResetToDefault();

        Assert.Equal(ToolbarButtonIds.Default, bar.Controller.ShownButtonIds);
        Assert.Equal(ToolbarButtonIds.NotShown(ToolbarButtonIds.Default), ListedButtonIds(picker));
        Assert.True(bar.Controller.IsEditingButtons);
    });

    [AvaloniaFact]
    public void IsDropTarget_OnlyInsideTheDialogBox() => WithWindow((window, _, _) =>
    {
        BarOf(window);
        var (picker, _) = Open(window);
        var overlay = picker.GetVisualDescendants().OfType<Panel>().First(p => p.Name == "PART_Overlay");

        Assert.True(picker.Controller.IsDropTarget(picker.ButtonPickerPanel));
        Assert.False(picker.Controller.IsDropTarget(overlay));
    });

    [AvaloniaFact]
    public void Filter_EmptyByDefault_ClearButtonHidden() => WithWindow((window, _, _) =>
    {
        BarOf(window);
        var (picker, _) = Open(window);

        Assert.False(picker.ClearButton.IsVisible);
        Assert.Equal(ListedButtonIds(picker), ListedButtonIds(picker, visibleOnly: true));
    });

    [AvaloniaFact]
    public void Filter_ShowsOnlyMatchingLabels_AndShowsClearButton() => WithWindow((window, _, _) =>
    {
        Assert.True(TranslationManager.LoadLanguage("en"));
        BarOf(window);
        var (picker, _) = Open(window);
        var listed = ListedButtonIds(picker);

        var label = PrintLabel();
        Assert.False(string.IsNullOrEmpty(label));

        picker.FilterBox.Text = label.ToUpperInvariant();

        Settle(window);

        Assert.True(picker.ClearButton.IsVisible);
        Assert.Contains(ToolbarButtonIds.Print, ListedButtonIds(picker, visibleOnly: true));
        Assert.True(ListedButtonIds(picker, visibleOnly: true).Length < listed.Length);
        Assert.Equal(listed.Order(StringComparer.Ordinal), ListedButtonIds(picker).Order(StringComparer.Ordinal));
    });

    [AvaloniaFact]
    public void Filter_EmptyText_ShowsAllAndHidesClearButton() => WithWindow((window, _, _) =>
    {
        BarOf(window);
        var (picker, _) = Open(window);
        picker.FilterBox.Text = "Print";
        Settle(window);

        picker.FilterBox.Text = string.Empty;

        Settle(window);

        Assert.False(picker.ClearButton.IsVisible);
        Assert.Equal(ListedButtonIds(picker), ListedButtonIds(picker, visibleOnly: true));
    });

    [AvaloniaFact]
    public void ClearButton_EmptiesTextAndShowsAll() => WithWindow((window, _, _) =>
    {
        BarOf(window);
        var (picker, _) = Open(window);
        picker.FilterBox.Text = "Print";
        Settle(window);

        picker.ClearButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        Settle(window);

        Assert.True(string.IsNullOrEmpty(picker.FilterBox.Text));
        Assert.False(picker.ClearButton.IsVisible);
        Assert.Equal(ListedButtonIds(picker), ListedButtonIds(picker, visibleOnly: true));
    });

    [AvaloniaFact]
    public void Filter_KeepsFilteredOutButtonsPlaces_SoTheListKeepsItsSize() => WithWindow((window, _, _) =>
    {
        BarOf(window);
        var (picker, _) = Open(window);
        var size = picker.ButtonPickerPanel.Bounds.Size;
        var count = picker.ButtonPickerPanel.Children.Count;

        picker.FilterBox.Text = "zzz-no-match";
        Settle(window);

        Assert.Empty(ListedButtonIds(picker, visibleOnly: true));
        Assert.Equal(count, picker.ButtonPickerPanel.Children.Count);
        Assert.Equal(size, picker.ButtonPickerPanel.Bounds.Size);
    });

    [AvaloniaFact]
    public void Filter_ListsMatchesFirst_EmptyTextRestoresOrder() => WithWindow((window, _, _) =>
    {
        Assert.True(TranslationManager.LoadLanguage("en"));
        BarOf(window);
        var (picker, _) = Open(window);
        var listed = ListedButtonIds(picker);
        Assert.NotEqual(ToolbarButtonIds.Print, listed[0]);

        picker.FilterBox.Text = PrintLabel();
        Settle(window);

        var visible = ListedButtonIds(picker, visibleOnly: true);
        Assert.Contains(ToolbarButtonIds.Print, visible);
        Assert.Equal(MatchesFirst(listed, visible), ListedButtonIds(picker));

        picker.FilterBox.Text = string.Empty;
        Settle(window);

        Assert.Equal(listed, ListedButtonIds(picker));
    });

    [AvaloniaFact]
    public void Filter_AddListedButton_GoesAmongMatchesOrAfterThem() => WithWindow((window, _, _) =>
    {
        Assert.True(TranslationManager.LoadLanguage("en"));
        BarOf(window);
        var (picker, _) = Open(window);
        var listed = ListedButtonIds(picker);
        RemoveListedButton(picker, ToolbarButtonIds.Print);
        RemoveListedButton(picker, ToolbarButtonIds.Crop);
        picker.FilterBox.Text = PrintLabel();
        Settle(window);

        picker.Controller.AddListedButton(ToolbarButtonIds.Print);
        picker.Controller.AddListedButton(ToolbarButtonIds.Crop);

        var visible = ListedButtonIds(picker, visibleOnly: true);
        Assert.Contains(ToolbarButtonIds.Print, visible);
        Assert.DoesNotContain(ToolbarButtonIds.Crop, visible);
        Assert.Equal(MatchesFirst(listed, visible), ListedButtonIds(picker));

        picker.FilterBox.Text = string.Empty;
        Settle(window);

        Assert.Equal(listed, ListedButtonIds(picker));
    });

    /// <summary>
    /// <paramref name="listed"/> with the <paramref name="matches"/> first, both parts keeping their order.
    /// </summary>
    private static string[] MatchesFirst(string[] listed, string[] matches) =>
        [.. listed.Where(matches.Contains), .. listed.Where(id => !matches.Contains(id))];

    [AvaloniaFact]
    public void Filter_AppliesToButtonsListedLater() => WithWindow((window, _, _) =>
    {
        BarOf(window);
        var (picker, _) = Open(window);
        RemoveListedButton(picker, ToolbarButtonIds.Print);
        picker.FilterBox.Text = "zzz-no-match";
        Settle(window);

        picker.Controller.AddListedButton(ToolbarButtonIds.Print);

        Assert.Contains(ToolbarButtonIds.Print, ListedButtonIds(picker));
        Assert.Empty(ListedButtonIds(picker, visibleOnly: true));
    });

    private sealed class MockFrameProvider : FrameProvider
    {
        public override long GetFrameCount() => 0;
        public override void Register(IFrameRunnerWorkItem callback) => callback.MoveNext(0);
    }
}
