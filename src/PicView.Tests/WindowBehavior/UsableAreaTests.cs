using Avalonia;
using Avalonia.Controls;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.WindowBehavior;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.ViewModels;

namespace PicView.Tests.WindowBehavior;

/// <summary>
/// A platform that tells how much room the desktop leaves a window, as Linux does.
/// </summary>
[Collection("Sequential")]
public class UsableAreaTests
{
    private readonly CoreViewModel _core;

    public UsableAreaTests()
    {
        SetDefaults();
        TranslationManager.Init();
        _core = new CoreViewModel(null, _ => new ImageModel());
    }

    [AvaloniaFact]
    public void HandleWindowScalingMode_ASizeLargerThanTheUsableArea_OpensInsideIt()
    {
        Settings.WindowProperties.Width = 750;
        Settings.WindowProperties.Height = 1024;
        var window = CreateWindow(new Size(1366, 736));

        WindowFunctions.HandleWindowScalingMode(window, isAppStart: true);

        Assert.Equal(750, window.Width);
        Assert.Equal(736, window.Height);
    }

    [AvaloniaFact]
    public void HandleWindowScalingMode_NoUsableAreaKnown_OpensAtTheSizeItHad()
    {
        Settings.WindowProperties.Height = 5000;
        var window = CreateWindow(null);

        WindowFunctions.HandleWindowScalingMode(window, isAppStart: true);

        Assert.Equal(5000, window.Height);
    }

    [AvaloniaFact]
    public void Screen_AUsableArea_IsTheWorkArea()
    {
        var whole = CreateWindow(null).WindowFitter.Screen;
        var limited = CreateWindow(new Size(300, 200)).WindowFitter.Screen;

        Assert.Equal(whole.LimitedTo(300, 200), limited);
        Assert.Equal(200, limited.WorkingAreaHeight);
    }

    private MainWindow CreateWindow(Size? area) =>
        new WindowWithUsableArea(area)
        {
            DataContext = new MainWindowViewModel(_core, _core.Translation, _core.AppSettings, _core.GallerySettings)
        };

    private sealed class WindowWithUsableArea(Size? area) : TestMainWindow(new NoAdapter())
    {
        public override Size? UsableArea => area;
    }

    private sealed class NoAdapter : PicView.Avalonia.Interfaces.IWindowModeAdapter
    {
        public bool SkipsInitialNativeState => false;

        public void EnterNativeState(MainWindow window, PicView.Core.Sizing.WindowModeState state)
        {
        }
    }
}
