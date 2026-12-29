using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.UI;
using PicView.Core.Config;
using PicView.Core.DebugTools;
using PicView.Core.Localization;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Avalonia.Views.UC.Buttons;

/// <summary>
/// Draws one entry of <see cref="ToolbarButtonCatalog"/>, and follows the state of the Main Window it is shown in.
/// Made by <see cref="ToolbarButtonFactory"/>, which also gives it its menu.
/// </summary>
/// <remarks>
/// Every one is a <see cref="ToggleIconButton"/>, whose theme is the ordinary button's while it is off, so an entry
/// without <see cref="ToolbarButtonEntry.IsOn"/> just stays off.
/// </remarks>
public partial class ToolbarButton : ToggleIconButton
{
    // The Main Window it follows, null while the button is off the bar, so a change that was still waiting for the UI
    // thread when it was taken off shows nothing
    private MainWindowViewModel? _window;
    private IDisposable? _following;

    public ToolbarButton(ToolbarButtonEntry entry)
    {
        Entry = entry;
        InitializeComponent();
        Classes.Add(HoverClassOf(entry));
        if (entry.Menu is ToolbarMenu.Navigation)
        {
            Classes.Add("navigation");
        }

        CommandParameter = entry.Action;
        IsRepeatEnabled = entry.RepeatsWhileHeld;
        Width = entry.Width;
        IconWidth = entry.IconWidth;
        IconHeight = entry.IconHeight;
        ShowIcons();
        if (entry.Text is { } text)
        {
            StepText = AddText(text);
        }

        if (entry.IsMirroredWithImage)
        {
            RenderTransform = new ScaleTransform();
        }

        ToolTip.SetTip(this, OwnToolTip());
        DataContextChanged += (_, _) => FollowWindow();
        AttachedToVisualTree += (_, _) => FollowWindow();
        DetachedFromVisualTree += (_, _) => StopFollowing();
    }

    public ToolbarButtonEntry Entry { get; }

    /// <summary>
    /// The text beside the icon, null for an entry without one.
    /// </summary>
    internal TextBlock? StepText { get; }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (Entry.Menu is ToolbarMenu.Navigation)
        {
            // Read at each press, as the setting may change while the button is shown
            UIHelper.SetButtonInterval(this);
        }

        base.OnPointerPressed(e);
    }

    private static string HoverClassOf(ToolbarButtonEntry entry)
    {
        if (entry.IsOn is not null)
        {
            return "BottomBarToggleHover";
        }

        return entry.IsDestructive ? "errorHover" : "BottomBarHover";
    }

    private void ShowIcons()
    {
        switch (FindIcon(Entry.Icon))
        {
            case DrawingImage off when Entry.IsOn is not null:
                OffIcon = off;
                OnIcon = Entry.OnIcon is null ? off : FindIcon(Entry.OnIcon) as DrawingImage;
                break;
            case DrawingImage drawing:
                Icon = drawing;
                break;
            case StreamGeometry geometry:
                Data = geometry;
                break;
        }
    }

    private static object? FindIcon(string? key)
    {
        if (key is not null && Application.Current.TryFindResource(key, out var icon))
        {
            return icon;
        }

        DebugHelper.LogDebug(nameof(ToolbarButton), nameof(FindIcon), $"There is no icon {key}");
        return null;
    }

    private TextBlock AddText(string text)
    {
        var icon = (Control)Content!;
        // A control has one parent, so the icon leaves the button before it joins the row
        Content = null;
        // The text follows the icon's color, hovered or not. Set here first, as an icon that still inherits its color
        // from the button raises no change when it is given that same color, and the text would stay black
        PathIcon.Foreground = Foreground;
        var stepText = new TextBlock
        {
            Text = text,
            Classes = { "txt" },
            Margin = new Thickness(5, 0),
            VerticalAlignment = VerticalAlignment.Center,
            [!TextBlock.ForegroundProperty] = PathIcon[!ForegroundProperty]
        };
        IconMargin = new Thickness(10, 0, 5, 0);
        Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, stepText } };
        return stepText;
    }

    private void FollowWindow()
    {
        StopFollowing();
        if (DataContext is not MainWindowViewModel window || !this.IsAttachedToVisualTree())
        {
            return;
        }

        _window = window;
        // Each may change on another thread, such as the one that shows the active tab's next image, and each shows
        // its current value as it is followed
        _following = Disposable.Combine(
            Entry.WatchEnabled(window).SubscribeOnUIThread(ShowEnabled,
                DebugHelper.LogError(nameof(ToolbarButton), nameof(ShowEnabled))),
            FollowToolTip(window),
            Entry.IsOn?.Invoke(window).AsObservable().SubscribeOnUIThread(ShowOn,
                DebugHelper.LogError(nameof(ToolbarButton), nameof(ShowOn))) ?? Disposable.Empty,
            Entry.IsMirroredWithImage
                ? WatchActiveTab(window, static tab => tab.Orientation.ScaleX.AsObservable())
                    .SubscribeOnUIThread(ShowMirroring,
                        DebugHelper.LogError(nameof(ToolbarButton), nameof(ShowMirroring)))
                : Disposable.Empty);
    }

    private IDisposable FollowToolTip(MainWindowViewModel window)
    {
        var log = DebugHelper.LogError(nameof(ToolbarButton), nameof(ShowToolTip));
        if (Entry.LiveToolTip is { } liveToolTip)
        {
            return WatchActiveTab(window, _ => liveToolTip(window).AsObservable()).SubscribeOnUIThread(ShowToolTip, log);
        }

        // Null for a window built with null collaborators (tests). The language may have changed while the button was
        // off the bar, so its text is read again at once
        return (window.Translation?.LanguageChanged ?? Observable.Empty<Unit>()).Prepend(Unit.Default)
            .SubscribeOnUIThread(ShowToolTip, log);
    }

    // What watch gives for the active tab, switching with it. While the window closes it has no tab, or a disposed
    // one, and nothing more to show
    private static Observable<T> WatchActiveTab<T>(MainWindowViewModel window, Func<TabViewModel, Observable<T>> watch) =>
        window.WindowTabs.ActiveTab
            .Select(watch, static (tab, watch) => tab is { IsDisposed: false } ? watch(tab) : Observable.Empty<T>())
            .Switch();

    private void StopFollowing()
    {
        _window = null;
        _following?.Dispose();
        _following = null;
    }

    private void ShowEnabled()
    {
        if (_window is { } window)
        {
            IsEnabled = Entry.IsEnabled(window);
        }
    }

    private void ShowOn()
    {
        if (_window is { } window && Entry.IsOn is { } isOn)
        {
            IsOn = isOn(window).Value;
        }
    }

    private void ShowToolTip()
    {
        if (_window is not { } window)
        {
            return;
        }

        if (Entry.LiveToolTip is not { } liveToolTip)
        {
            ToolTip.SetTip(this, OwnToolTip());
        }
        else if (window.WindowTabs.ActiveTab.CurrentValue is { IsDisposed: false })
        {
            ToolTip.SetTip(this, liveToolTip(window).Value);
        }
    }

    private void ShowMirroring()
    {
        if (_window?.WindowTabs.ActiveTab.CurrentValue is { IsDisposed: false } tab &&
            RenderTransform is ScaleTransform transform)
        {
            transform.ScaleX = tab.Orientation.ScaleX.Value;
        }
    }

    private string? OwnToolTip() => (Entry.ToolTip ?? Entry.Label)(TranslationManager.Translation);
}
