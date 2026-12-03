using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using PicView.Avalonia.Animations;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.FileSystem;
using PicView.Avalonia.Services;
using PicView.Avalonia.UI;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Avalonia.Views.Main;

/// <summary>
/// Resizes the current image. Its layout follows the width it has: two columns when they fit, else a single column
/// (<see cref="AdaptiveView.CompactPseudoClass"/>).
/// </summary>
public partial class SingleImageResizeView : AdaptiveView
{
    /// <summary>
    /// The least width of a text box, slider or list.
    /// </summary>
    public const double MinimumFieldWidth = 130;

    /// <summary>
    /// The widest the controls grow, so they stay readable on a wide edge.
    /// </summary>
    public const double MaximumContentWidth = 560;

    private readonly BorderPulse _conversionPulse = new();
    private DisposableBag _disposables;
    private bool _isInitialized;

    public SingleImageResizeView()
    {
        PreferredWidth = 460;
        InitializeComponent();
        ExpandButton.Click += (_, _) => ToggleOptions();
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
        _conversionPulse.Dispose();
        _disposables.Dispose();
        if (DataContext is MainWindowViewModel mainVm)
        {
            mainVm.ResizeImageViewModel?.Dispose();
            mainVm.ResizeImageViewModel = null;
        }

        PixelWidthTextBox.KeyDown -= TextBoxOnKeyDown;
        PixelHeightTextBox.KeyDown -= TextBoxOnKeyDown;
        PercentWidthTextBox.KeyDown -= TextBoxOnKeyDown;
        PercentHeightTextBox.KeyDown -= TextBoxOnKeyDown;
    }

    /// <summary>
    /// Pulses Convert To, to show where the format is picked when the tool is opened to convert. Waits for the layout,
    /// so a view that is only now being shown pulses once it is on screen.
    /// </summary>
    public void PulseConversion()
    {
        global::Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            ConversionPanel.BringIntoView();
            _conversionPulse.Pulse(ConversionPulse);
        }, global::Avalonia.Threading.DispatcherPriority.Loaded);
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
        vm.IsPercentage.Subscribe(_ => SyncUnitRadioButtons(vm)).AddTo(ref _disposables);
        vm.IsNoResize.Subscribe(_ => SyncUnitRadioButtons(vm)).AddTo(ref _disposables);

        // UI -> VM: the group unchecks the other, so only a check is acted on
        PixelsRadioButton.IsCheckedChanged += (_, _) =>
        {
            if (PixelsRadioButton.IsChecked is true)
            {
                vm.IsNoResize.Value = false;
                vm.IsPercentage.Value = false;
            }
        };
        PercentageRadioButton.IsCheckedChanged += (_, _) =>
        {
            if (PercentageRadioButton.IsChecked is true)
            {
                vm.IsNoResize.Value = false;
                vm.IsPercentage.Value = true;
            }
        };
        NoResizeRadioButton.IsCheckedChanged += (_, _) =>
        {
            if (NoResizeRadioButton.IsChecked is true)
            {
                vm.IsNoResize.Value = true;
            }
        };

        // Button clicks
        SaveButton.Click += async (_, _) => await vm.SaveImage().ConfigureAwait(false);
        SaveAsButton.Click += async (_, _) => await vm.SaveImageAs().ConfigureAwait(false);
        ResetButton.Click += (_, _) => vm.ResetSettings();
        CancelButton.Click += (_, _) => vm.CloseAction?.Invoke();
        LinkChainButton.Click += (_, _) => vm.ToggleAspectRatio();

        PixelWidthTextBox.KeyDown += TextBoxOnKeyDown;
        PixelHeightTextBox.KeyDown += TextBoxOnKeyDown;
        PercentWidthTextBox.KeyDown += TextBoxOnKeyDown;
        PercentHeightTextBox.KeyDown += TextBoxOnKeyDown;
    }

    // Not resizing wins over the unit, which is kept for when a size is asked for again
    private void SyncUnitRadioButtons(ResizeImageViewModel vm)
    {
        Dispatcher.Invoke(() =>
        {
            var isNoResize = vm.IsNoResize.CurrentValue;
            var isPercentage = vm.IsPercentage.CurrentValue;
            NoResizeRadioButton.IsChecked = isNoResize;
            PercentageRadioButton.IsChecked = !isNoResize && isPercentage;
            PixelsRadioButton.IsChecked = !isNoResize && !isPercentage;
        });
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

    // Shows or hides the options under the Expand button, with its arrow pointing the way it would go next
    private void ToggleOptions()
    {
        var isExpanded = !OptionsGrid.IsVisible;
        OptionsGrid.IsVisible = isExpanded;
        // The options change what the view needs, which the scroller around them does not pass on to it or its dock
        InvalidateNeeds();

        var resourceName = isExpanded ? "FilledArrowUpGeometry" : "FilledArrowDownGeometry";
        if (this.TryFindResource(resourceName, out var geometry) && geometry is StreamGeometry arrow)
        {
            ExpandButton.Data = arrow;
        }

        if (isExpanded)
        {
            // Brings the options into view when the form scrolls, once they have been laid out
            global::Avalonia.Threading.Dispatcher.UIThread.Post(() => OptionsGrid.BringIntoView(),
                global::Avalonia.Threading.DispatcherPriority.Background);
        }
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