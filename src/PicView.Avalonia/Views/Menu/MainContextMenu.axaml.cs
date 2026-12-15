using Avalonia.Controls;
using Avalonia.Interactivity;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Input;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.Views.Menu;

/// <summary>
/// The main view's menu, shown on right-click where nothing else has its own menu. The main view makes it the first
/// time it is right-clicked.
/// </summary>
public partial class MainContextMenu : ContextMenu
{
    public MainContextMenu()
    {
        InitializeComponent();

        if (OperatingSystem.IsMacOS())
        {
            LockScreenItem.IsVisible = false;
        }
    }

    protected override Type StyleKeyOverride => typeof(ContextMenu);

    /// <summary>
    /// Runs the Contextual Action an item of the Animation menu names in its <c>Tag</c>, as its Keybind would on an
    /// animated image.
    /// </summary>
    private void AnimationMenuItem_OnClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm && sender is MenuItem { Tag: string contextualAction })
        {
            AnimatedImageActions.TryRun(TopLevel.GetTopLevel(PlacementTarget) as MainWindow, vm, contextualAction);
        }
    }
}
