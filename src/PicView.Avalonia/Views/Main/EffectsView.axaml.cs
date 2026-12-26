using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using ImageMagick;
using PicView.Core.DebugTools;
using PicView.Core.ToolWindows;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Avalonia.Views.Main;

public partial class EffectsView : UserControl
{
    private DisposableBag _disposables;
    private bool _isInitialized;

    public EffectsView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    /// <summary>Asks the tool to close, as Cancel does. Set by the tool that shows the view.</summary>
    public Action? CloseRequested { get; set; }

    /// <summary>Releases the render subscription when the tool closes, not when it moves between states.</summary>
    public void Teardown() => _disposables.Dispose();

    private void OnLoaded(object? sender, EventArgs e)
    {
        if (_isInitialized || DataContext is not MainWindowViewModel { Effects: { } effects } mainVm)
        {
            return;
        }

        _isInitialized = true;
        PointerPressed += OnPointerPressed;
        ResetButton.Click += async (_, _) => await RemoveEffects().ConfigureAwait(false);
        ClearEffectsItem.Click += async (_, _) => await RemoveEffects().ConfigureAwait(false);
        CancelButton.Click += (_, _) => CloseRequested?.Invoke();
        CloseItem.Click += (_, _) => CloseRequested?.Invoke();

        effects.Rendered
            .Subscribe(mainVm,
                static (magick, mainVm) => mainVm.WindowTabs.ActiveTab.Value.ShowStandIn(magick.ToWriteableBitmap()),
                DebugHelper.LogError<MainWindowViewModel>(nameof(EffectsView), nameof(effects.Rendered)))
            .AddTo(ref _disposables);
    }

    private void MoveWindow(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainWindowViewModel { Effects.State.CurrentValue: ToolWindowState.Windowed } &&
            TopLevel.GetTopLevel(this) is Window window)
        {
            window.BeginMoveDrag(e);
        }
    }

    public async Task RemoveEffects()
    {
        if (DataContext is not MainWindowViewModel { Effects: { } effects } mainVm)
        {
            return;
        }
        await Dispatcher.UIThread.InvokeAsync(effects.DiscardEffects);
        await mainVm.WindowTabs.ReloadAsync().ConfigureAwait(false);
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsRightButtonPressed)
        {
            ContextMenu?.Open();
        }
    }
}
