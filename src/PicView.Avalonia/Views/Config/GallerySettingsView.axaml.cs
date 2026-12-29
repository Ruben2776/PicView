using Avalonia.Controls;

namespace PicView.Avalonia.Views.Config;

/// <summary>
/// The Settings window's gallery page. Its thumbnail stretches, Gallery Display Mode and item sizes bind to the Active
/// Main Window's, and so follow when another Main Window becomes active; its spacing, line spacing, mouse behavior
/// and motion photo badges are shared by every window.
/// </summary>
public partial class GallerySettingsView : UserControl
{
    public GallerySettingsView()
    {
        InitializeComponent();
    }
}
