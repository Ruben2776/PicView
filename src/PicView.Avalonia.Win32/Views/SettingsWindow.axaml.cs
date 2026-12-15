using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using PicView.Avalonia.ColorManagement;
using PicView.Avalonia.CustomControls;
using PicView.Core.Config;
using PicView.Core.FileAssociations;
using PicView.Core.ViewModels;
using PicView.Core.WindowsNT.FileAssociation;
using R3;

namespace PicView.Avalonia.Win32.Views;

public partial class SettingsWindow : GenericWindow
{
    public SettingsWindow(SettingsWindowConfig config)
    {
        InitializeComponent();
        if (!Settings.Theme.Dark)
        {
            SettingsButton.Background = Brushes.White;
            if (Application.Current.TryGetResource("TitleBarBorderColor",
                    Application.Current.RequestedThemeVariant, out var borderColor)
                && borderColor is Color color)
            {
                SettingsButton.BorderThickness = new Thickness(1, 0, 0, 0);
                SettingsButton.BorderBrush = new SolidColorBrush(color);
            }
        }
        else
        {
            SettingsRectangle.IsVisible = false;
        }
        ThemeManager.ApplyBackdrop(this, SettingsView);
        Loaded += delegate
        {
            SettingsView.Focus();
            if (DataContext is not CoreViewModel core)
            {
                return;
            }
            
            core.SettingsViewModel.RestoreLastTab(config.WindowProperties.LastTab, config.WindowProperties.ScrollOffset);
            SettingsView.ScrollToPendingOffset();

            GoForwardButton.Command = core.SettingsViewModel?.GoForwardCommand;
            GoBackButton.Command = core.SettingsViewModel?.GoBackCommand;
            HomeButton.Command = core.SettingsViewModel?.GoHomeCommand;
        };
        KeyDown += (_, e) =>
        {
            var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
            switch (e.Key)
            {
                case Key.F when ctrl:
                    FocusFilterBox();
                    break;
            }
        };

        InitializeFileAssociationManager();
    }

    private void FocusFilterBox()
    {
        var filterBox = SettingsView.FindControl<Control>("FilterBox");
        var isFilterBoxEffectivelyVisible = filterBox?.Bounds is { Width: > 0, Height: > 0 };
        if (isFilterBoxEffectivelyVisible)
        {
            filterBox?.Focus();
        }
    }

    private static void InitializeFileAssociationManager()
    {
        var iIFileAssociationService = new WindowsFileAssociationService();
        FileAssociationManager.Initialize(iIFileAssociationService);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        if (DataContext is not CoreViewModel vm)
        {
            return;
        }

        var properties = e.GetCurrentPoint(this).Properties;
        switch (properties.PointerUpdateKind)
        {
            case PointerUpdateKind.XButton1Pressed:
            {
                if (vm.SettingsViewModel.GoBackCommand.CanExecute())
                {
                    vm.SettingsViewModel.GoBackCommand.Execute(Unit.Default);
                }

                break;
            }
            case PointerUpdateKind.XButton2Pressed:
            {
                if (vm.SettingsViewModel.GoForwardCommand.CanExecute())
                {
                    vm.SettingsViewModel.GoForwardCommand.Execute(Unit.Default);
                }

                break;
            }
        }
    }
}