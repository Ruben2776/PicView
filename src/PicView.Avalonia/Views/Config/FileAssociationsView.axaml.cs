using Avalonia.Controls;
using PicView.Core.FileAssociations;

namespace PicView.Avalonia.Views.Config;

public partial class FileAssociationsView : UserControl
{
    public FileAssociationsView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            OpenButton.IsEnabled = FileAssociationManager.IsAvailable;
            NeedInstallText.IsVisible = !FileAssociationManager.IsAvailable;
        };
    }
}