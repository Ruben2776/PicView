using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using PicView.Avalonia.ColorManagement;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.FileSystem;
using PicView.Avalonia.Navigation;
using PicView.Core.DebugTools;
using PicView.Core.Localization;
using PicView.Core.Sizing;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Avalonia.Views.Components;

public partial class StartUpMenu : UserControl
{
    private IDisposable? _fileHistorySubscription;

    public StartUpMenu()
    {
        MinHeight = SizeDefaults.WindowMinSize;
        MinWidth = SizeDefaults.WindowMinSize;
        InitializeComponent();

        SizeChanged += (_, e) => ResponsiveSize(e.NewSize.Width);
        Loaded += StartUpMenu_Loaded;
    }

    private void StartUpMenu_Loaded(object? sender, RoutedEventArgs e)
    {
        FilePasteLabel.Content = TranslationManager.Translation.FilePaste ?? "Paste";
        OpenLastFileLabel.Content = TranslationManager.Translation.OpenLastFile ?? "Open Last File";

        SelectFileButton.PointerEntered += SelectFileButtonOnPointerEntered;
        SelectFileButton.PointerExited  += SelectFileButtonOnPointerExited;
        SelectFileButton.Click += SelectFileButtonOnClick;

        OpenLastFileButton.PointerEntered += OpenLastFileLabelOnPointerEntered;
        OpenLastFileButton.PointerExited += OpenLastFileLabelOnPointerExited;
        OpenLastFileButton.Click += OpenLastFileButtonOnClick;

        // The last file is part of File History, so the button follows it
        if (TopLevel.GetTopLevel(this) is MainWindow { ViewModel: { } viewModel })
        {
            // A tab that has not opened a source yet still takes the dock commands, so docking from the menu sets how
            // the gallery shows once the ImageViewer opens; the tab's first open calls it again, which does nothing
            if (DataContext is TabViewModel tab)
            {
                tab.Gallery.Initialize(viewModel.GallerySettings);
            }

            _fileHistorySubscription?.Dispose();
            // The record's value until the settings are published, as the menu shows before they are
            _fileHistorySubscription = viewModel.AppSettings.Observe(static s => s.IsFileHistoryEnabled.AsObservable(),
                    static () => Settings.Navigation.IsFileHistoryEnabled).Subscribe(isEnabled =>
                {
                    if (Dispatcher.UIThread.CheckAccess())
                    {
                        OpenLastFileButton.IsEnabled = isEnabled;
                    }
                    else
                    {
                        Dispatcher.UIThread.Post(() => OpenLastFileButton.IsEnabled = isEnabled);
                    }
                },
                DebugHelper.LogError(nameof(StartUpMenu), nameof(StartUpMenu_Loaded)));
        }

        PasteButton.PointerEntered += PasteButtonOnPointerEntered;
        PasteButton.PointerExited += PasteButtonOnPointerExited;
        PasteButton.AddHandler(PointerPressedEvent, PasteClick, RoutingStrategies.Tunnel);
    }

    private async ValueTask PasteClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not TabViewModel || TopLevel.GetTopLevel(this) is not MainWindow { ViewModel: { } vm } mainWindow)
        {
            return;
        }

        // The paste's own Loading derives the viewer, and its end the menu again if nothing was pasted
        if (mainWindow.ClipboardPasteService is not null)
        {
            await mainWindow.ClipboardPasteService.PasteAsync(vm).ConfigureAwait(true);
        }
    }

    private void OpenLastFileButtonOnClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not MainWindow { ViewModel: { } vm } mainWindow)
        {
            return;
        }
        _ = UINavigationHelper.OpenLastFile(mainWindow, vm).ConfigureAwait(false);
    }

    private void PasteButtonOnPointerExited(object? sender, PointerEventArgs e)
    {
        if (!this.TryFindResource("PasteBrush", Application.Current.RequestedThemeVariant, out var brush))
        {
            return;
        }

        if (!this.TryFindResource("StartUpMenuForeground", Application.Current.RequestedThemeVariant, out var color))
        {
            return;
        }

        var pasteBrush = brush as SolidColorBrush;
        pasteBrush.Color = color as Color? ?? default;
    }

    private void PasteButtonOnPointerEntered(object? sender, PointerEventArgs e)
    {
        if (!this.TryFindResource("PasteBrush", Application.Current.RequestedThemeVariant, out var brush))
        {
            return;
        }

        var selectFileBrush = brush as SolidColorBrush;
        selectFileBrush.Color = ColorManager.PrimaryAccentColor;
    }

    private void OpenLastFileLabelOnPointerExited(object? sender, PointerEventArgs e)
    {
        if (!this.TryFindResource("OpenLastFileBrush", Application.Current.RequestedThemeVariant, out var brush))
        {
            return;
        }

        if (!this.TryFindResource("StartUpMenuForeground", Application.Current.RequestedThemeVariant, out var color))
        {
            return;
        }

        var selectFileBrush = brush as SolidColorBrush;
        selectFileBrush.Color = color as Color? ?? default;
    }

    private void OpenLastFileLabelOnPointerEntered(object? sender, PointerEventArgs e)
    {
        if (!this.TryFindResource("OpenLastFileBrush", Application.Current.RequestedThemeVariant, out var brush))
        {
            return;
        }

        var selectFileBrush = brush as SolidColorBrush;
        selectFileBrush.Color = ColorManager.PrimaryAccentColor;
    }

    private void SelectFileButtonOnClick(object? sender, RoutedEventArgs e)
    {
        // There is problems with DataContext and commands, so just use event
        if (TopLevel.GetTopLevel(this) is not MainWindow { ViewModel: { } vm } mainWindow)
        {
            return;
        }
        _ = FilePicker.SelectAndLoadFile(mainWindow, vm).ConfigureAwait(false);
    }

    private void SelectFileButtonOnPointerExited(object? sender, PointerEventArgs e)
    {
        if (!this.TryFindResource("SelectFileBrush", Application.Current.RequestedThemeVariant, out var brush))
        {
            return;
        }

        if (!this.TryFindResource("StartUpMenuForeground", Application.Current.RequestedThemeVariant, out var color))
        {
            return;
        }

        var selectFileBrush = brush as SolidColorBrush;
        selectFileBrush.Color = color as Color? ?? default;
    }

    private void SelectFileButtonOnPointerEntered(object? sender, PointerEventArgs e)
    {
        if (!this.TryFindResource("SelectFileBrush", Application.Current.RequestedThemeVariant, out var brush))
        {
            return;
        }
        
        var selectFileBrush = brush as SolidColorBrush;
        selectFileBrush.Color = ColorManager.PrimaryAccentColor;
    }

    public void ResponsiveSize(double width)
    {
        const int breakPoint = 900;
        const int bottomMargin = 16;
        const int logoWidth = 350;

        LogoViewbox.Height = double.NaN;

        var state = TopLevel.GetTopLevel(this) is MainWindow mainWindow ? mainWindow.WindowModeState : default;
        var fillsScreen = state.Mode is WindowMode.Fullscreen or WindowMode.Maximized;
        if (fillsScreen)
        {
            ShowFullLogo();
        }
        // An AutoFit window follows the menu, so an unsized menu would grow to the full logo's size
        else if (state.AutoFit && double.IsNaN(Width))
        {
            ShowIcon();
            return;
        }

        switch (width)
        {
            case < breakPoint:
                ShowIcon();
                break;
            case > breakPoint:
                ShowFullLogo();
                break;
        }

        return;

        void ShowIcon()
        {
            if (this.TryFindResource("LogoImage", Application.Current.RequestedThemeVariant, out var icon))
                Logo.Source = icon as DrawingImage;
            LogoViewbox.Width = logoWidth;
            Buttons.Margin = new Thickness(0, 0, 0, bottomMargin);
            Buttons.VerticalAlignment = VerticalAlignment.Bottom;
        }

        void ShowFullLogo()
        {
            if (this.TryFindResource("LogoFullImage", Application.Current.RequestedThemeVariant, out var logo))
                Logo.Source = logo as DrawingImage;
            LogoViewbox.Width = double.NaN;
            if (fillsScreen)
            {
                Buttons.Margin = new Thickness(0, 0, 0, bottomMargin + SizeDefaults.WindowMinSize / 2);
                Buttons.VerticalAlignment = VerticalAlignment.Bottom;
            }
            else
            {
                Buttons.Margin = new Thickness(0, 220, 25, bottomMargin - 100);
                Buttons.VerticalAlignment = VerticalAlignment.Center;
            }
        }
    }
    
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _fileHistorySubscription?.Dispose();
        _fileHistorySubscription = null;

        SelectFileButton.PointerEntered -= SelectFileButtonOnPointerEntered;
        SelectFileButton.PointerExited -= SelectFileButtonOnPointerExited;
        SelectFileButton.Click -= SelectFileButtonOnClick;
        
        OpenLastFileButton.PointerEntered -= OpenLastFileLabelOnPointerEntered;
        OpenLastFileButton.PointerExited -= OpenLastFileLabelOnPointerExited;
        OpenLastFileButton.Click -= OpenLastFileButtonOnClick;
        
        PasteButton.PointerEntered -= PasteButtonOnPointerEntered;
        PasteButton.PointerExited -= PasteButtonOnPointerExited;
        PasteButton.RemoveHandler(PointerPressedEvent, PasteClick);
    }
}