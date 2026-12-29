using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Resizing;
using PicView.Avalonia.UI;
using PicView.Avalonia.Views.Main;
using PicView.Core.DebugTools;
using PicView.Core.Extensions;
using PicView.Core.FileHandling;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Avalonia.Controllers;

public class ImageInfoViewController(ImageInfoView view) : IDisposable
{
    private DisposableBag _disposables;
    private bool _isDisposed;

    public void Initialize()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (view.DataContext is not MainWindowViewModel vm || vm.InfoWindow is null)
            {
                return;
            }

            ResponsiveResizeUpdate(vm);

            view.KeyDown += OnKeyDown;
            view.PointerPressed += OnPointerPressed;
            view.CloseItem.Click += OnCloseClick;
            view.PixelWidthTextBox.KeyDown += OnPixelWidthKeyDown;
            view.PixelHeightTextBox.KeyDown += OnPixelHeightKeyDown;
            view.PixelWidthTextBox.KeyUp += OnPixelWidthKeyUp;
            view.PixelHeightTextBox.KeyUp += OnPixelHeightKeyUp;
            view.ResetPixelWidthButton.Click += OnResetPixelSizeClick;
            view.ResetPixelHeightButton.Click += OnResetPixelSizeClick;
            view.SizeChanged += OnSizeChanged;
            view.FileNameTextBox.KeyDown += OnFileNameKeyDown;
            view.FullPathTextBox.KeyDown += OnFullPathKeyDown;
            view.DirectoryNameTextBox.KeyDown += OnDirectoryNameKeyDown;
            view.OrientationBox.SelectionChanged += OnReadOnlyChoiceBoxSelectionChanged;
            view.CompressionBox.SelectionChanged += OnReadOnlyChoiceBoxSelectionChanged;
            view.ResolutionUnitBox.DropDownClosed += OnExifChoiceBoxDropDownClosed;
            view.ColorRepresentationBox.DropDownClosed += OnExifChoiceBoxDropDownClosed;
            view.MeteringModeBox.DropDownClosed += OnExifChoiceBoxDropDownClosed;
            view.ExposureProgramBox.DropDownClosed += OnExifChoiceBoxDropDownClosed;
            view.ContrastBox.DropDownClosed += OnExifChoiceBoxDropDownClosed;
            view.SaturationBox.DropDownClosed += OnExifChoiceBoxDropDownClosed;
            view.SharpnessBox.DropDownClosed += OnExifChoiceBoxDropDownClosed;
            view.WhiteBalanceBox.DropDownClosed += OnExifChoiceBoxDropDownClosed;
            view.FlashModeBox.DropDownClosed += OnExifChoiceBoxDropDownClosed;
            view.LightSourceBox.DropDownClosed += OnExifChoiceBoxDropDownClosed;
            view.PhotometricInterpretationBox.DropDownClosed += OnExifChoiceBoxDropDownClosed;

            // Whatever the active tab shows: a file, a clipboard, base64 or URL image, a renamed file, and the tab
            // switched to, also when the window was opened from a blank tab, whose empty model clears the values
            vm.WindowTabs.ActiveTabShown
                .SubscribeAwait((View: view, ViewModel: vm), static async (tab, state, ct) =>
                {
                    var (view, vm) = state;
                    var model = tab.Model;
                    await vm.InfoWindow.UpdateValuesAsync(model, ct).ConfigureAwait(false);
                    await Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        var directoryName = model.FileInfo?.DirectoryName;
                        if (!string.Equals(view.DirectoryNameTextBox.Text, directoryName, StringComparison.Ordinal))
                        {
                            view.DirectoryNameTextBox.Text = directoryName;
                        }
                        view.FileSizeBox.Text = model.FileInfo is { Exists: true } file ? file.Length.GetReadableFileSize() : null;
                        view.GoogleLinkButton.IsEnabled = !string.IsNullOrWhiteSpace(vm.Exif?.GoogleLink?.CurrentValue);
                        view.BingLinkButton.IsEnabled = !string.IsNullOrWhiteSpace(vm.Exif?.BingLink?.CurrentValue);
                    });
                }, DebugHelper.LogError<(ImageInfoView View, MainWindowViewModel ViewModel)>(
                    nameof(ImageInfoViewController), nameof(TabOverviewViewModel.ActiveTabShown)))
                .AddTo(ref _disposables);

            vm.InfoWindow.IsLoading.Value = false;
        }, DispatcherPriority.Background);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down:
            case Key.PageDown:
                view.ScrollViewer.LineDown();
                break;
            case Key.Up:
            case Key.PageUp:
                view.ScrollViewer.LineUp();
                break;
            case Key.Home:
                view.ScrollViewer.ScrollToHome();
                break;
            case Key.End:
                view.ScrollViewer.ScrollToEnd();
                break;
        }
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(view).Properties.IsRightButtonPressed || IsFromPopUp(e.Source))
        {
            return;
        }
        view.MainContextMenu.Open();
    }

    /// <summary>
    /// Whether <paramref name="source"/> is in a pop-up open over Image Info, which keeps its clicks to itself.
    /// </summary>
    internal static bool IsFromPopUp(object? source) =>
        source is Visual visual && visual.FindAncestorOfType<AnimatedPopUp>(includeSelf: true) is not null;

    // Once the menu has closed, since closing the tool takes the menu's own view away
    private void OnCloseClick(object? sender, RoutedEventArgs e) =>
        Dispatcher.UIThread.Post(() => view.CloseRequested?.Invoke());

    private void OnPixelWidthKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && view.DataContext is MainWindowViewModel { InfoWindow: not null } vm)
        {
            _ = Task.Run(() => vm.InfoWindow.ResizeImageAsync(true, view.PixelWidthTextBox.Text, view.PixelHeightTextBox.Text));
        }
    }

    private void OnPixelHeightKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && view.DataContext is MainWindowViewModel { InfoWindow: not null } vm)
        {
            _ = Task.Run(() => vm.InfoWindow.ResizeImageAsync(false, view.PixelWidthTextBox.Text, view.PixelHeightTextBox.Text));
        }
    }

    private void OnPixelWidthKeyUp(object? sender, KeyEventArgs e)
    {
        AdjustAspectRatio(view.PixelWidthTextBox);
    }

    private void OnPixelHeightKeyUp(object? sender, KeyEventArgs e)
    {
        AdjustAspectRatio(view.PixelHeightTextBox);
    }

    // Both boxes, since they keep the aspect ratio: one size put back is both put back
    private void OnResetPixelSizeClick(object? sender, RoutedEventArgs e)
    {
        if (view.DataContext is not MainWindowViewModel { Exif: { } exif, InfoWindow: { } infoWindow })
        {
            return;
        }

        var width = exif.PixelWidth.CurrentValue;
        var height = exif.PixelHeight.CurrentValue;
        view.PixelWidthTextBox.Text = width.ToString(CultureInfo.CurrentCulture);
        view.PixelHeightTextBox.Text = height.ToString(CultureInfo.CurrentCulture);
        infoWindow.UpdatePrintSizes(width, height);
    }

    private void OnSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (view.DataContext is MainWindowViewModel vm)
        {
            ResponsiveResizeUpdate(vm);
        }
    }

    private void OnFileNameKeyDown(object? sender, KeyEventArgs e)
    {
        // A Single Image, such as a pasted one, has no file to rename
        if (e.Key is not Key.Enter || view.DataContext is not MainWindowViewModel vm ||
            vm.WindowTabs.ActiveTab.Value.Model.FileInfo?.DirectoryName is not { } directory)
        {
            return;
        }

        var newPath = Path.Combine(directory, view.FileNameTextBox.Text ?? string.Empty);
        _ = Task.Run(() => HandleRename(vm, newPath));
    }

    private void OnFullPathKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter && view.DataContext is MainWindowViewModel vm)
        {
            _ = Task.Run(() => HandleRename(vm, view.FullPathTextBox.Text ?? string.Empty));
        }
    }

    private void OnDirectoryNameKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not Key.Enter || view.DataContext is not MainWindowViewModel vm ||
            vm.WindowTabs.ActiveTab.Value.Model.FileInfo is not { } file)
        {
            return;
        }

        var newPath = Path.Combine(view.DirectoryNameTextBox.Text ?? string.Empty, file.Name);
        _ = Task.Run(() => HandleRename(vm, newPath));
    }

    // Orientation and Compression only show the file's choice: one picked, with the mouse or the arrow keys, goes back
    // to it at once. Posted, so the box has finished its own selection change first
    private void OnReadOnlyChoiceBoxSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox { Tag: ExifChoiceField { IsReadOnly: true } field })
        {
            Dispatcher.UIThread.Post(field.ShowFileChoice);
        }
    }

    // The dropdowns of enumerated Exif tags, such as Contrast, each carry their field in Tag
    private void OnExifChoiceBoxDropDownClosed(object? sender, EventArgs e)
    {
        if (sender is ComboBox { Tag: ExifChoiceField field } && view.DataContext is MainWindowViewModel { Exif: { } exif })
        {
            _ = Task.Run(() => exif.CommitChoiceAsync(field));
        }
    }

    private void SetLoadingState(bool isLoading)
    {
        view.ParentPanel.Opacity = isLoading ? 0.1 : 1;
        view.ParentPanel.IsHitTestVisible = !isLoading;
        view.SpinWaiter.IsVisible = isLoading;
    }

    private async Task HandleRename(MainWindowViewModel vm, string newPath)
    {
        if (string.IsNullOrWhiteSpace(newPath))
        {
            return;
        }

        var tab = vm.WindowTabs.ActiveTab.Value;
        if (tab.FileInfo.CurrentValue is not { } oldFile ||
            oldFile.FullName.Equals(newPath, FilePaths.Comparison))
        {
            return;
        }

        using var busy = tab.ClaimBusy();
        await Dispatcher.UIThread.InvokeAsync(() => SetLoadingState(true));
        try
        {
            var isRenamed = await RenameHelper.RenameAction(vm, newPath).ConfigureAwait(false);
            if (isRenamed)
            {
                await vm.InfoWindow!.UpdateValuesAsync(vm.WindowTabs.ActiveTab.Value.Model, CancellationToken.None).ConfigureAwait(false);
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    var model = vm.WindowTabs.ActiveTab.Value.Model;
                    if (!string.Equals(view.DirectoryNameTextBox.Text, model.FileInfo.DirectoryName, StringComparison.Ordinal))
                    {
                        view.DirectoryNameTextBox.Text = model.FileInfo.DirectoryName;
                    }
                    view.FileSizeBox.Text = model.FileInfo?.Length.GetReadableFileSize();
                });
            }
        }
        finally
        {
            await Dispatcher.UIThread.InvokeAsync(() => SetLoadingState(false));
        }
    }

    private void ResponsiveResizeUpdate(MainWindowViewModel vm)
    {
        if (!Application.Current.TryGetResource("ScrollBarThickness", Application.Current.ActualThemeVariant,
                out var value))
        {
            return;
        }

        if (value is not double scrollBarThickness)
        {
            return;
        }

        var panelWidth = double.IsNaN(view.ParentPanel.Width) ? view.ParentPanel.Bounds.Width : view.ParentPanel.Width;
        panelWidth = panelWidth is 0 ? view.MinWidth : panelWidth;

        vm.InfoWindow?.ResponsiveResizeUpdate(panelWidth, scrollBarThickness);
    }

    private void AdjustAspectRatio(TextBox sender)
    {
        if (view.DataContext is not MainWindowViewModel vm || vm.InfoWindow is null)
        {
            return;
        }

        var pixelWidth = vm.WindowTabs.ActiveTab.Value.Model.PixelWidth;
        var pixelHeight = vm.WindowTabs.ActiveTab.Value.Model.PixelHeight;
        var aspectRatio = (double)pixelWidth / pixelHeight;
        AspectRatioHelper.SetAspectRatioForTextBox(view.PixelWidthTextBox, view.PixelHeightTextBox, sender == view.PixelWidthTextBox, aspectRatio,
            pixelWidth, pixelHeight);

        if (!uint.TryParse(view.PixelWidthTextBox.Text, out var width) ||
            !uint.TryParse(view.PixelHeightTextBox.Text, out var height))
        {
            return;
        }

        if (width <= 0 || height <= 0)
        {
            return;
        }
        
        vm.InfoWindow.UpdatePrintSizes(width, height);
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }
        _isDisposed = true;

        view.KeyDown -= OnKeyDown;
        view.PointerPressed -= OnPointerPressed;
        view.CloseItem.Click -= OnCloseClick;
        view.PixelWidthTextBox.KeyDown -= OnPixelWidthKeyDown;
        view.PixelHeightTextBox.KeyDown -= OnPixelHeightKeyDown;
        view.PixelWidthTextBox.KeyUp -= OnPixelWidthKeyUp;
        view.PixelHeightTextBox.KeyUp -= OnPixelHeightKeyUp;
        view.ResetPixelWidthButton.Click -= OnResetPixelSizeClick;
        view.ResetPixelHeightButton.Click -= OnResetPixelSizeClick;
        view.SizeChanged -= OnSizeChanged;
        view.FileNameTextBox.KeyDown -= OnFileNameKeyDown;
        view.FullPathTextBox.KeyDown -= OnFullPathKeyDown;
        view.DirectoryNameTextBox.KeyDown -= OnDirectoryNameKeyDown;
        view.OrientationBox.SelectionChanged -= OnReadOnlyChoiceBoxSelectionChanged;
        view.CompressionBox.SelectionChanged -= OnReadOnlyChoiceBoxSelectionChanged;
        view.ResolutionUnitBox.DropDownClosed -= OnExifChoiceBoxDropDownClosed;
        view.ColorRepresentationBox.DropDownClosed -= OnExifChoiceBoxDropDownClosed;
        view.MeteringModeBox.DropDownClosed -= OnExifChoiceBoxDropDownClosed;
        view.ExposureProgramBox.DropDownClosed -= OnExifChoiceBoxDropDownClosed;
        view.ContrastBox.DropDownClosed -= OnExifChoiceBoxDropDownClosed;
        view.SaturationBox.DropDownClosed -= OnExifChoiceBoxDropDownClosed;
        view.SharpnessBox.DropDownClosed -= OnExifChoiceBoxDropDownClosed;
        view.WhiteBalanceBox.DropDownClosed -= OnExifChoiceBoxDropDownClosed;
        view.FlashModeBox.DropDownClosed -= OnExifChoiceBoxDropDownClosed;
        view.LightSourceBox.DropDownClosed -= OnExifChoiceBoxDropDownClosed;
        view.PhotometricInterpretationBox.DropDownClosed -= OnExifChoiceBoxDropDownClosed;

        _disposables.Dispose();
        GC.SuppressFinalize(this);
    }
}

