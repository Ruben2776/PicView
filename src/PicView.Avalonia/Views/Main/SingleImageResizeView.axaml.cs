using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.FileSystem;
using PicView.Avalonia.Services;
using PicView.Avalonia.UI;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Avalonia.Views.Main;

/// <summary>
/// Resizes the current image. Its layout follows the width it has: two columns when they fit, else a single column
/// (<see cref="CompactPseudoClass"/>).
/// </summary>
public partial class SingleImageResizeView : UserControl
{
    /// <summary>
    /// The pseudo class of the view while its controls sit in a single column.
    /// </summary>
    public const string CompactPseudoClass = ":compact";

    /// <summary>
    /// The least width of a text box, slider or list. Two columns of them fit in <see cref="TwoColumnWidth"/>.
    /// </summary>
    public const double MinimumFieldWidth = 130;

    /// <summary>
    /// The widest the controls grow, so they stay readable on a wide edge.
    /// </summary>
    public const double MaximumContentWidth = 560;

    // The link button between the columns, with its margin, and the form's margin on either side
    private const double LinkWidth = 50;
    private const double SideMargins = 32;

    /// <summary>
    /// The least width that fits two columns. Below it the view is compact.
    /// </summary>
    public const double TwoColumnWidth = MinimumFieldWidth * 2 + LinkWidth + SideMargins;

    // The width the view asks for when the room allows it
    private const double PreferredWidth = 460;
    private const double PreferredCompactWidth = 260;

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
        PercentWidthTextBox.KeyDown -= TextBoxOnKeyDown;
        PercentHeightTextBox.KeyDown -= TextBoxOnKeyDown;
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
        vm.IsPercentage.Subscribe(isPercentage => Dispatcher.Invoke(() =>
        {
            PercentageRadioButton.IsChecked = isPercentage;
            PixelsRadioButton.IsChecked = !isPercentage;
        })).AddTo(ref _disposables);

        // UI -> VM: the group unchecks the other, so only a check is acted on
        PixelsRadioButton.IsCheckedChanged += (_, _) =>
        {
            if (PixelsRadioButton.IsChecked is true)
            {
                vm.IsPercentage.Value = false;
            }
        };
        PercentageRadioButton.IsCheckedChanged += (_, _) =>
        {
            if (PercentageRadioButton.IsChecked is true)
            {
                vm.IsPercentage.Value = true;
            }
        };

        // Button clicks
        SaveButton.Click += async (_, _) => await vm.SaveImage().ConfigureAwait(false);
        SaveAsButton.Click += async (_, _) => await vm.SaveImageAs().ConfigureAwait(false);
        ResetButton.Click += (_, _) => vm.ResetSettings();
        CancelButton.Click += (_, _) => vm.CloseAction?.Invoke();
        LinkChainButton.Click += (_, _) => vm.ToggleAspectRatio();
        ExpandButton.Click += (_, _) => ToggleOptions();
        
        PixelWidthTextBox.KeyDown += TextBoxOnKeyDown;
        PixelHeightTextBox.KeyDown += TextBoxOnKeyDown;
        PercentWidthTextBox.KeyDown += TextBoxOnKeyDown;
        PercentHeightTextBox.KeyDown += TextBoxOnKeyDown;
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

    /// <summary>
    /// Picks the layout from the width the view is given: compact below <see cref="TwoColumnWidth"/>. With no limit,
    /// as at a side of the Main Window, it takes two columns. The dock measures it free again whenever its content
    /// changes, such as when the options expand, so the free layout must not hang on the docked state: that state is
    /// set after the first measure, and the view would turn compact on the next one. It asks for a width that suits
    /// its layout where the room allows, as a window that follows its content gives it the whole screen.
    /// </summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        var free = !double.IsFinite(availableSize.Width);
        var compact = !free && availableSize.Width < TwoColumnWidth;
        // Set before the children are measured, so they are measured in the layout they show
        PseudoClasses.Set(CompactPseudoClass, compact);

        var preferred = Math.Min(compact ? PreferredCompactWidth : PreferredWidth, availableSize.Width);
        var desired = base.MeasureOverride(free ? availableSize.WithWidth(preferred) : availableSize);
        return desired.WithWidth(Math.Max(desired.Width, preferred));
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