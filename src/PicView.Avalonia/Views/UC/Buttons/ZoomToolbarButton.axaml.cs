using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using PicView.Avalonia.Input;
using PicView.Avalonia.UI;
using PicView.Avalonia.Views.UC.Menus;
using PicView.Core.DebugTools;
using PicView.Core.Extensions;
using PicView.Core.Keybindings;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Avalonia.Views.UC.Buttons;

/// <summary>
/// Zooms out and in, and shows the active tab's Zoom Level in a box, where typing a level and pressing Enter zooms to it.
/// </summary>
public partial class ZoomToolbarButton : Button
{
    /// <summary>The highest Zoom Level the box accepts.</summary>
    internal const int MaxLevel = 6400;

    private IDisposable? _levelSubscription;

    public ZoomToolbarButton()
    {
        InitializeComponent();
        ToolbarContextMenu.Use<RotationContextMenu>(this);
        // Tunnel, so the box's own Enter handling cannot take the key first
        ZoomPercentBox.AddHandler(KeyDownEvent, OnBoxKeyDown, RoutingStrategies.Tunnel);
        DataContextChanged += (_, _) => FollowZoomLevel();
        AttachedToVisualTree += (_, _) => FollowZoomLevel();
        DetachedFromVisualTree += (_, _) => StopFollowing();
    }

    /// <summary>
    /// Reads a Zoom Level typed into the box: a whole percent from 1 to <see cref="MaxLevel"/>, with or without a
    /// trailing percent sign.
    /// </summary>
    internal static bool TryParseLevel(string? text, out int level)
    {
        var trimmed = text.AsSpan().Trim();
        if (trimmed.EndsWith("%"))
        {
            trimmed = trimmed[..^1].TrimEnd();
        }

        return int.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out level) &&
               level is >= 1 and <= MaxLevel;
    }

    private void FollowZoomLevel()
    {
        StopFollowing();
        if (DataContext is not MainWindowViewModel vm || !IsAttachedToVisualTree())
        {
            return;
        }

        // The active tab's level, which may change on the thread that shows the tab's next image
        _levelSubscription = vm.WindowTabs.ActiveTab
            .Select(static Observable<int> (tab) => tab.Zoom.Level)
            .Switch()
            .SubscribeOnUIThread(ShowLevel, DebugHelper.LogError(nameof(ZoomToolbarButton), nameof(FollowZoomLevel)));
    }

    private bool IsAttachedToVisualTree() => TopLevel.GetTopLevel(this) is not null;

    private void StopFollowing()
    {
        _levelSubscription?.Dispose();
        _levelSubscription = null;
    }

    private void ShowLevel()
    {
        if (DataContext is MainWindowViewModel vm)
        {
            ZoomPercentBox.Text = StringExtensions.CombineWithPercentage(vm.WindowTabs.ActiveTab.CurrentValue.Zoom.Level.CurrentValue);
        }
    }

    private void OnBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not Key.Enter || DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        e.Handled = true;
        if (TryParseLevel(ZoomPercentBox.Text, out var level))
        {
            // A typed level zooms as the presets do, under the same rule
            _ = ViewerActions.ZoomToLevel(vm, Actions.ZoomTo100, level);
        }

        // The level reached, which differs from the one typed when zooming out is avoided, or the old one when it
        // was not a level
        ShowLevel();
    }
}
