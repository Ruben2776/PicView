using Avalonia.Controls;
using Avalonia.Input;
using PicView.Avalonia.ColorManagement;
using PicView.Avalonia.CustomControls;

namespace PicView.Avalonia.MacOS.Views;

public partial class ConvertWindow : GenericWindow
{
    public ConvertWindow()
    {
        InitializeComponent();
        ThemeManager.ApplyBackdrop(this, BackgroundPanel);
    }
}