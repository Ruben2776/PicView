using PicView.Avalonia.CustomControls;

namespace PicView.Avalonia.MacOS.Views;

public partial class MacOSTitlebar : MainTitleBar
{
    public MacOSTitlebar()
    {
        InitializeComponent();
        SharedDropDownMenuButton = DropDownMenuButton;
        SharedSearchButton = SearchButton;
        SharedEditableTitlebar = EditableTitlebar;
        
        Loaded += (_, _) =>
        {
            if (!Settings.Theme.Dark && !Settings.Theme.GlassTheme)
            {
                SetLightTheme();
            }
        };
    }

    private void SetLightTheme()
    {
        DropDownMenuButton.Classes.Remove("altHover");
        DropDownMenuButton.Classes.Add("hover");
        
        CreateTabButton.Classes.Remove("altHover");
        CreateTabButton.Classes.Add("hover");
        
        SearchButton.Classes.Remove("altHover");
        SearchButton.Classes.Add("hover");
    }
}