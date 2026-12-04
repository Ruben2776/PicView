using PicView.Avalonia.ColorManagement;
using PicView.Avalonia.CustomControls;

namespace PicView.Avalonia.Win32.Views;

public partial class EffectsWindow : GenericWindow
{
    public EffectsWindow()
    {
        InitializeComponent();
        ThemeManager.ApplyBackdrop(this, EffectsView);
        // The title bar's Clear Effects does what the same item in the view's context menu does
        ClearEffectsItem.Click += async (_, _) => await EffectsView.RemoveEffects().ConfigureAwait(false);
    }
}