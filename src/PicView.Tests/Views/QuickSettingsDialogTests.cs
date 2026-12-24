using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.UC.PopUps;
using PicView.Core.Keybindings;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.ViewModels;
using PicView.Tests.Config;

namespace PicView.Tests.Views;

[Collection("Sequential")]
public class QuickSettingsDialogTests
{
    public QuickSettingsDialogTests()
    {
        SetDefaults();
        Assert.True(TranslationManager.LoadLanguage("en"));
    }

    [AvaloniaTheory]
    [InlineData(Actions.ToggleScroll, "Toggle scroll")]
    [InlineData(Actions.ToggleLooping, "Toggle looping")]
    public void ToggleButton_Tooltip_NamesWhatItToggles(string action, string tooltip)
    {
        var core = new CoreViewModel(null, _ => new ImageModel(), GlobalSettingsAccess.Active(StartedSettings.New()));
        core.Translation.UpdateLanguage();
        var main = new MainWindowViewModel(core, core.Translation, core.AppSettings, core.GallerySettings);
        var dialog = new QuickSettingsDialog();
        var window = new Window
        {
            Width = 800, Height = 600, DataContext = main, Content = new Panel { Children = { dialog } }
        };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();

            var button = Assert.Single(dialog.GetVisualDescendants().OfType<TextToggleButton>(),
                button => button.CommandParameter as string == action);

            Assert.Equal(tooltip, ToolTip.GetTip(button));
        }
        finally
        {
            window.Close();
        }
    }
}
