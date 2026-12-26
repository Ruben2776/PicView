using Avalonia.Controls;
using PicView.Avalonia.ColorManagement;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Interfaces;
using PicView.Avalonia.Views.Main;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.Linux.Views;

public partial class EffectsWindow : GenericWindow, IToolWindowShell
{
    public EffectsWindow(MainWindowViewModel vm)
    {
        DataContext = vm;
        InitializeComponent();
        ThemeManager.ApplyBackdrop(this, ParentBorder);
        // The title bar's Clear Effects does what the same item in the view's context menu does
        ClearEffectsItem.Click += async (_, _) =>
        {
            if (ToolView is EffectsView effectsView)
            {
                await effectsView.RemoveEffects().ConfigureAwait(false);
            }
        };
    }

    public Control? ToolView
    {
        get => ToolHost.Child;
        set => ToolHost.Child = value;
    }
}