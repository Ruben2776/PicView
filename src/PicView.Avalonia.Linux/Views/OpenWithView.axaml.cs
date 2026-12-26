using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using PicView.Avalonia.ColorManagement;
using PicView.Avalonia.UI;
using PicView.Core.Linux.AppLaunching;
using PicView.Core.Localization;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.Linux.Views;

public partial class OpenWithView : Window
{
    private bool _isLaunchingApp;
    private string? _filePath;

    public OpenWithView()
    {
        InitializeComponent();
    }

    public OpenWithView(string path) : this()
    {
        _filePath = path;
        Start();
    }

    public void Start()
    {
        ThemeManager.ApplyBackdrop(this, MainPanel);
        if (!Settings.Theme.Dark && !Settings.Theme.GlassTheme)
        {
            MainPanel.Background = UIHelper.GetMenuBackgroundColor();
        }

        Loaded += OnLoaded;

        // Close when window loses focus
        Deactivated += OnDeactivated;

        // Close on Escape
        KeyDown += OnKeyDown;

        Focusable = true;
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        if (_filePath is null)
        {
            if (DataContext is not MainWindowViewModel vm)
            {
                return;
            }

            _filePath = vm.WindowTabs.ActiveTab.CurrentValue.FileInfo.CurrentValue?.FullName;
        }

        Focus();

        CancelButton.Click += (_, _) => Close();

        var filePath = _filePath;
        if (string.IsNullOrWhiteSpace(filePath))
        {
            SpinWaiter.IsVisible = false;
            return;
        }

        _ = Task.Run(async () =>
        {
            var apps = await AssociatedApplications.GetApplicationsForFileAsync(filePath).ConfigureAwait(false);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                foreach (var app in apps)
                {
                    var btn = new Button
                    {
                        Classes = { "AltHover" },
                        Width = 300,
                        Padding = new Thickness(0, 5, 0, 5),
                        Content = new TextBlock
                        {
                            Text = app.Name,
                            VerticalAlignment = VerticalAlignment.Center,
                            Classes = { "txt" },
                            MaxWidth = 250,
                            TextTrimming = TextTrimming.CharacterEllipsis
                        }
                    };

                    // Launch the app with the file and close the window only if launching succeeded
                    btn.Click += async (_, _) =>
                    {
                        _isLaunchingApp = true; // Prevent the deactivated event from closing before the launch completes
                        ErrorText.IsVisible = false;
                        btn.IsEnabled = false;
                        var launched = await AppLauncher.LaunchAppWithFileAsync(app.DesktopFilePath, filePath).ConfigureAwait(true);
                        if (!launched)
                        {
                            // Keep the picker open so the user can choose another application or retry
                            _isLaunchingApp = false;
                            btn.IsEnabled = true;
                            ErrorText.Text = TranslationManager.Translation?.UnexpectedError
                                             ?? "The application could not be launched.";
                            ErrorText.IsVisible = true;
                            return;
                        }

                        Close();
                    };

                    ParentPanel.Children.Add(btn);
                }

                SpinWaiter.IsVisible = false;
            });
        });
    }

    private void OnDeactivated(object? sender, EventArgs e)
    {
        if (!_isLaunchingApp)
        {
            Close();
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        Deactivated -= OnDeactivated;
        KeyDown -= OnKeyDown;
        base.OnClosed(e);
    }
}