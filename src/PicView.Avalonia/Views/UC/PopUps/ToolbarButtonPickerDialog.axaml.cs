using PicView.Avalonia.Controllers;
using PicView.Avalonia.CustomControls;

namespace PicView.Avalonia.Views.UC.PopUps;

public partial class ToolbarButtonPickerDialog : AnimatedPopUp
{
    /// <summary>
    /// Made with the picker, so it lists the bar's buttons as soon as it is attached.
    /// </summary>
    public ToolbarButtonPickerDialogController Controller { get; }

    public ToolbarButtonPickerDialog()
    {
        InitializeComponent();
        Controller = new ToolbarButtonPickerDialogController(this);
        Controller.Initialize();
    }
}
