using System.Diagnostics.CodeAnalysis;
using PicView.Core.Availability;
using PicView.Core.Localization;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Core.Config;

/// <summary>
/// What one toolbar button is, listed in <see cref="ToolbarButtonCatalog"/>.
/// </summary>
public sealed class ToolbarButtonEntry
{
    /// <summary>A button that shows an icon and runs an Action.</summary>
    public ToolbarButtonEntry(string id, string action, string icon, Func<LanguageModel, string?> label,
        ToolbarMenu menu) : this(id, label, menu)
    {
        Action = action;
        Icon = icon;
    }

    /// <summary>A button that brings its own control.</summary>
    public ToolbarButtonEntry(string id, Func<LanguageModel, string?> label, ToolbarMenu menu)
    {
        Id = id;
        Label = label;
        Menu = menu;
    }

    /// <summary>What the button is saved by, see <see cref="ToolbarButtonIds"/>.</summary>
    public string Id { get; }

    /// <summary>One of <see cref="Keybindings.Actions"/>.</summary>
    public string? Action { get; }

    /// <summary>A key in Icons.axaml.</summary>
    public string? Icon { get; }

    [MemberNotNullWhen(false, nameof(Action), nameof(Icon))]
    public bool HasOwnControl => Action is null || Icon is null;

    /// <summary>The name of the button.</summary>
    public Func<LanguageModel, string?> Label { get; }

    public ToolbarMenu Menu { get; }

    /// <summary>Sets both <see cref="IconWidth"/> and <see cref="IconHeight"/>.</summary>
    public double IconSize
    {
        init => IconWidth = IconHeight = value;
    }

    public double IconWidth { get; init; } = 16;

    public double IconHeight { get; init; } = 16;

    public double Width { get; init; } = 38;

    /// <summary>Shown beside the icon.</summary>
    public string? Text { get; init; }

    /// <summary>The button's tooltip, when it is not <see cref="Label"/>.</summary>
    public Func<LanguageModel, string?>? ToolTip { get; init; }

    /// <summary>The tooltip in the toolbar button picker.</summary>
    public Func<LanguageModel, string?>? PickerToolTip { get; init; }

    /// <summary>A tooltip that changes with the state, read for the tab that is active when it is called.</summary>
    public Func<MainWindowViewModel, IReadOnlyBindableReactiveProperty<string?>>? LiveToolTip { get; init; }

    /// <summary>
    /// Makes the button a toggle. It must be the window's own state: it is read once, as the button is shown, and the
    /// button does not follow a tab switch for it.
    /// </summary>
    public Func<MainWindowViewModel, IReadOnlyBindableReactiveProperty<bool>>? IsOn { get; init; }

    /// <summary>The icon of a toggle that is on, when it is not <see cref="Icon"/>.</summary>
    public string? OnIcon { get; init; }

    /// <summary>Hovering it warns in red.</summary>
    public bool IsDestructive { get; init; }

    public bool RepeatsWhileHeld { get; init; } = true;

    /// <summary>The button is flipped when the image is.</summary>
    public bool IsMirroredWithImage { get; init; }

    /// <summary>A previous or next arrow, which leaves a narrow bar last.</summary>
    public bool IsNavigationArrow { get; init; }

    /// <summary>
    /// The button navigates or rotates, which resizes an AutoFit window, so the cursor is put back on it for the next
    /// click.
    /// </summary>
    public bool KeepsCursor =>
        Menu is ToolbarMenu.Navigation || Id is ToolbarButtonIds.RotateLeft or ToolbarButtonIds.RotateRight;

    /// <summary>
    /// Whether the button can be pressed in <paramref name="window"/>: its Action is available, or it navigates and
    /// the gallery is expanded, where Previous and Next move its selection and the other arrows show another file. For
    /// a button with its own control the answer is true, and the control decides for itself (One to One greys itself
    /// out).
    /// </summary>
    public bool IsEnabled(MainWindowViewModel window)
    {
        if (HasOwnControl)
        {
            return true;
        }

        if (window.Availability.Allows(Action))
        {
            return true;
        }

        return ActionRules.IsNavigation(ActionRules.RuleOf(Action)) &&
               window.WindowTabs.ActiveTab.CurrentValue is { IsDisposed: false } tab &&
               tab.Gallery.IsGalleryExpanded.CurrentValue;
    }

    /// <summary>
    /// The answer <see cref="IsEnabled"/> gives, now and after each change, across tab switches.
    /// </summary>
    public Observable<bool> WatchEnabled(MainWindowViewModel window)
    {
        if (HasOwnControl)
        {
            return Observable.Return(true);
        }

        var rule = ActionRules.RuleOf(Action);
        if (!ActionRules.IsNavigation(rule))
        {
            return window.Availability.Watch(Action);
        }

        return window.Availability
            .WatchActiveTab(rule, static (tab, rule) => Observable.CombineLatest(
                ActionAvailability.NavigationFlag(tab, rule), tab.Gallery.IsGalleryExpanded,
                static (canNavigate, isExpanded) => canNavigate || isExpanded))
            .DistinctUntilChanged();
    }
}
