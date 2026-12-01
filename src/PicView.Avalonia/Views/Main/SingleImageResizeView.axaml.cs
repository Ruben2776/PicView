using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.FileSystem;
using PicView.Avalonia.UI;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Avalonia.Views.Main;

public partial class SingleImageResizeView : UserControl
{
    private DisposableBag _disposables;
    private bool _isInitialized;

    public SingleImageResizeView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    /// <summary>
    /// Asks the tool to close, as Cancel and a finished save do. Set by the tool that shows the view.
    /// </summary>
    public Action? CloseRequested { get; set; }

    /// <summary>
    /// Releases what the view set up. Called once the tool has closed, not when the view only moves between states,
    /// which loads it again.
    /// </summary>
    public void Teardown()
    {
        _disposables.Dispose();
        if (DataContext is MainWindowViewModel mainVm)
        {
            mainVm.ResizeImageViewModel?.Dispose();
            mainVm.ResizeImageViewModel = null;
        }

        PixelWidthTextBox.KeyDown -= TextBoxOnKeyDown;
        PixelHeightTextBox.KeyDown -= TextBoxOnKeyDown;
    }

    // Loaded again each time the view moves to another state, so set up once
    private void OnLoaded(object? sender, EventArgs e)
    {
        if (_isInitialized || DataContext is not MainWindowViewModel mainVm)
        {
            return;
        }

        _isInitialized = true;
        mainVm.ResizeImageViewModel.Initialize(mainVm);
        var vm = mainVm.ResizeImageViewModel;

        vm.CloseAction = SafeClose;
        vm.PickFileAction = SafePickAsync;
        vm.ShowMessageAction = message => TooltipHelper.ShowTooltipMessage(mainVm, message, true);

        RegisterEventHandlers(mainVm);

        vm.ShowReset.Value = false;
    }

    private void SafeClose()
    {
        Dispatcher.Invoke(() => CloseRequested?.Invoke());
    }
    
    private static async ValueTask<string?> SafePickAsync(string file, string extension) 
        => await FilePicker.PickFileForSavingAsync(file, extension).ConfigureAwait(false);

    private void RegisterEventHandlers(MainWindowViewModel mainVm)
    {
        var vm = mainVm.ResizeImageViewModel!;

        // VM -> UI sync
        vm.IsLoading.Subscribe(SetLoadingState).AddTo(ref _disposables);
        vm.IsKeepingAspectRatio.Subscribe(ToggleLinkChain).AddTo(ref _disposables);

        // Button clicks
        SaveButton.Click += async (_, _) => await vm.SaveImage().ConfigureAwait(false);
        SaveAsButton.Click += async (_, _) => await vm.SaveImageAs().ConfigureAwait(false);
        ResetButton.Click += (_, _) => vm.ResetSettings();
        CancelButton.Click += (_, _) => vm.CloseAction?.Invoke();
        LinkChainButton.Click += (_, _) => vm.ToggleAspectRatio();
        
        PixelWidthTextBox.KeyDown += TextBoxOnKeyDown;
        PixelHeightTextBox.KeyDown += TextBoxOnKeyDown;
    }

    private void TextBoxOnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not Key.Enter || DataContext is not MainWindowViewModel mainVm)
        {
            return;
        }
        var vm = mainVm.ResizeImageViewModel;
        _ = vm.SaveImage();
    }

    private void SetLoadingState(bool isLoading)
    {
        Dispatcher.Invoke(() =>
        {
            ParentContainer.Opacity = isLoading ? 0.1 : 1;
            ParentContainer.IsHitTestVisible = !isLoading;
            SpinWaiter.IsVisible = isLoading;
        });
    }

    private void ToggleLinkChain(bool isKeepingAspectRatio)
    {
        var resourceName = isKeepingAspectRatio ? "LinkChainImage" : "UnlinkChainImage";
        if (Application.Current.TryGetResource(resourceName, Application.Current.RequestedThemeVariant, out var link) && link is DrawingImage linkImage)
        {
            LinkChainButton.Icon = linkImage;
        }
    }

    // Only a Windowed view moves its own window. Docked, the Main Window is its top level, and a Floating window moves
    // itself when the press reaches it.
    private void MoveWindow(object? sender, PointerPressedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is Window window and not (MainWindow or FloatingToolWindow))
        {
            window.BeginMoveDrag(e);
        }
    }
}