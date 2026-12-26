using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Core.DebugTools;
using PicView.Core.IPlatform;
using PicView.Core.Sizing;
using PicView.Core.ViewModels;
using PicView.Core.Gallery;
using R3;
using ImageViewer = PicView.Avalonia.Views.Components.ImageViewer;
using NavigableView = PicView.Avalonia.Views.Components.NavigableView;

namespace PicView.Avalonia.Navigation;

/// <summary>
/// What one Main Window does when a tab it shows changes: its image viewer follows each Fit of a new image, the sphere
/// follows the active tab, and the taskbar progress follows the tab's <see cref="TabViewModel.Shown"/> change on the
/// UI thread. The gallery loads its items by itself (ADR-0010). Attaching may happen on any thread, and attaching
/// reacts to nothing by itself.
/// </summary>
public sealed class NavigationSubscriptions : ITabHookups
{
    private readonly MainWindowViewModel _mainWindowViewModel;

    // The tab that was active before the latest switch, whose sphere closes when another tab takes its place
    private TabViewModel _activeTab;

    public NavigationSubscriptions(MainWindow mainWindow, MainWindowViewModel mainWindowViewModel)
    {
        _mainWindowViewModel = mainWindowViewModel;
        _activeTab = mainWindowViewModel.WindowTabs.ActiveTab.Value;
        mainWindow.Disposables.Add(mainWindow.WindowFitter.Fits.Subscribe(FollowFit,
            DebugHelper.LogError(nameof(NavigationSubscriptions), nameof(FollowFit))));
        mainWindow.Disposables.Add(mainWindowViewModel.WindowTabs.ActiveTab.Skip(1).Subscribe(FollowActiveTab,
            DebugHelper.LogError(nameof(NavigationSubscriptions), nameof(FollowActiveTab))));
    }

    public IDisposable Attach(TabViewModel tabViewModel)
    {
        // Made once here, so each image shown posts the same delegate instead of making a closure
        Action showProgress = () => UpdateImage.SetTaskbarProgress(_mainWindowViewModel, tabViewModel);
        return Dispatcher.UIThread.Invoke(() => Disposable.Combine(
            // Posted, never invoked: the thread that showed the image does not wait for the window
            tabViewModel.Shown
                .Subscribe(showProgress,
                    static (_, showProgress) => Dispatcher.UIThread.Post(showProgress, DispatcherPriority.Send),
                    DebugHelper.LogError<Action>(
                        nameof(NavigationSubscriptions), nameof(UpdateImage.SetTaskbarProgress)))));
    }

    // Fits publish on the UI thread. The tab reset its Zoom Factor when it published the image; the control's
    // transform follows here, after the Fit, so the scale it reports meets the new Fit Scale (ADR-0016). A tab that
    // showed its image in the background gets its NewImage Fit when it is shown again, so its own viewer resets then
    private void FollowFit(Fitted fitted)
    {
        var tab = _mainWindowViewModel.WindowTabs.ActiveTab.CurrentValue;
        if (fitted.Cause is not FitCause.NewImage || tab.CurrentView.Value is not NavigableView { Viewer: { } viewer })
        {
            return;
        }

        if (Settings.Zoom.ResetZoomOnChange)
        {
            viewer.ResetZoomSlim();
        }

        if (viewer is ImageViewer imageViewer)
        {
            imageViewer.UpdateMotionPhoto(tab);
            imageViewer.UpdatePanorama(tab);
        }
    }

    // A tab switch closes the sphere of the tab left behind, without refusing it, and lets the tab switched to open
    // its own. A return to a tab that showed nothing new gets an Input Fit, which FollowFit leaves alone
    private void FollowActiveTab(TabViewModel tab)
    {
        var previous = Interlocked.Exchange(ref _activeTab, tab);
        if (ReferenceEquals(previous, tab))
        {
            return;
        }

        if (Dispatcher.UIThread.CheckAccess())
        {
            SwitchPanorama(previous, tab);
        }
        else
        {
            Dispatcher.UIThread.Post(() => SwitchPanorama(previous, tab));
        }
    }

    private static void SwitchPanorama(TabViewModel previous, TabViewModel tab)
    {
        // Only a tab whose image viewer was made and shown can have its sphere up
        if (previous.CurrentView.Value is NavigableView { Viewer: ImageViewer previousViewer })
        {
            previousViewer.ClosePanorama();
        }

        if (tab.CurrentView.Value is NavigableView { Viewer: ImageViewer viewer })
        {
            viewer.UpdatePanorama(tab);
        }
    }
}
