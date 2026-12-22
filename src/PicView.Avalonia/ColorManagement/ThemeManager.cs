using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using PicView.Avalonia.CustomControls;
using PicView.Core.ColorHandling;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.ColorManagement;
public static class ThemeManager
{
    public enum Theme
    {
        Dark = 0,
        Light = 1,
        Glass = 2
    }
    
    /// <summary>
    /// Switches to <paramref name="theme"/>. Picking another theme than the current one stops following the system
    /// appearance; the Settings view model sets the theme it shows as it is made, which is not a choice.
    /// </summary>
    public static void SetTheme(Theme theme)
    {
        var application = Application.Current;
        var isAnotherTheme = theme != CurrentTheme;

        if (isAnotherTheme)
        {
            Settings.Theme.UseSystemTheme = false;
        }

        // StyleInclude breaks trimming and AOT

        switch (theme)
        {
            default:
                Settings.Theme.Dark = true;
                Settings.Theme.GlassTheme = false;
                application.RequestedThemeVariant = ThemeVariant.Dark;
                break;
            case Theme.Light:
                Settings.Theme.Dark = false;
                Settings.Theme.GlassTheme = false;
                application.RequestedThemeVariant = ThemeVariant.Light;
                break;
            case Theme.Glass:
                Settings.Theme.GlassTheme = true;
                application.RequestedThemeVariant = ThemeVariant.Light;
                break;
        }
        
        ColorManager.UpdateAccentColors(Settings.Theme.ColorTheme);

        if (isAnotherTheme)
        {
            RefreshBackdrops();
        }
    }

    private static Theme CurrentTheme =>
        Settings.Theme.GlassTheme ? Theme.Glass : Settings.Theme.Dark ? Theme.Dark : Theme.Light;

    /// <summary>
    /// Sets the theme the application starts in, following the system appearance while <c>UseSystemTheme</c> is on.
    /// </summary>
    public static void DetermineTheme(Application application)
    {
        if (Settings.Theme.GlassTheme)
        {
            application.RequestedThemeVariant = ThemeVariant.Light;
        }
        else if (Settings.Theme.UseSystemTheme)
        {
            ApplySystemTheme(application);
            Settings.Theme.UseSystemTheme = false;
        }
        else
        {
            application.RequestedThemeVariant = Settings.Theme.Dark ? ThemeVariant.Dark : ThemeVariant.Light;
        }
    }
    
    internal static void ApplySystemTheme(Application application)
    {
        if (application.PlatformSettings.GetColorValues() is {} systemValues)
        {
            if (systemValues.ThemeVariant is PlatformThemeVariant.Dark)
            {
                ApplyDark();
            }
            else
            {
                ApplyLight();
            }
            return;
        }

        ApplyDark();
        return;
        
        void ApplyDark()
        {
            application.RequestedThemeVariant = ThemeVariant.Dark;
            Settings.Theme.Dark = true;
        }
        
        void ApplyLight()
        {
            application.RequestedThemeVariant = ThemeVariant.Light;
            Settings.Theme.Dark = false;
        }
    }
    
    public static void SetColorTheme(int colorIndex)
    {
        // A color picked by hand is kept, not matched to the system accent again on the next start
        Settings.Theme.UseSystemAccent = false;
        ColorManager.UpdateAccentColors(colorIndex);
    }

    /// <summary>
    /// The style classes, styled in the Window theme, for the backdrops other than the blur, which is the theme's
    /// default. A window carries the class of its backdrop and no other.
    /// </summary>
    public const string BackdropNoneClass = "backdrop-none";

    /// <inheritdoc cref="BackdropNoneClass"/>
    public const string BackdropTransparentClass = "backdrop-transparent";

    /// <inheritdoc cref="BackdropNoneClass"/>
    public const string BackdropMicaClass = "backdrop-mica";

    /// <summary>
    /// The style class, styled in the Window theme, that tints the blur light. Windows carry it in the light theme, next
    /// to the class of their backdrop. The glass theme shares the light theme's variant but keeps the dark tint, which
    /// its white text needs.
    /// </summary>
    public const string BackdropLightClass = "backdrop-light";

    /// <summary>
    /// Whether windows show a material behind their content (the blur or Mica), so their backgrounds can stay clear.
    /// </summary>
    public static bool HasBackdropEffect => WindowBackdrops.HasEffect(WindowBackdrops.Current);

    /// <summary>
    /// The view each tool window paints its background with, and the tool window background laid over it while the
    /// window has no backdrop material. Weak, so a closed window is not kept.
    /// </summary>
    private static readonly ConditionalWeakTable<Window, ToolWindowBackground> ToolWindowBackgrounds = new();

    private sealed class ToolWindowBackground(Control view)
    {
        public Control View { get; } = view;

        /// <summary>
        /// Takes the tool window background off again, back to whatever the view was given in XAML or code.
        /// </summary>
        public IDisposable? Override { get; set; }
    }

    /// <summary>
    /// Gives the window the backdrop <see cref="WindowBackdrops.Current"/> asks for, and keeps doing so when
    /// <see cref="SetBackdrop"/> changes it. Without a backdrop material, <paramref name="view"/> is painted with
    /// <see cref="BackgroundManager.GetToolWindowBg"/>; with one, the view keeps its own background.
    /// </summary>
    /// <param name="window">The tool window.</param>
    /// <param name="view">The control that paints the window's background.</param>
    /// <remarks>Call after <c>InitializeComponent</c>, on the UI thread.</remarks>
    public static void ApplyBackdrop(Window window, Control view)
    {
        if (ToolWindowBackgrounds.TryGetValue(window, out var previous))
        {
            previous.Override?.Dispose();
        }

        ToolWindowBackgrounds.AddOrUpdate(window, new ToolWindowBackground(view));
        ApplyBackdrop(window);
    }

    /// <summary>
    /// Gives the window the backdrop <see cref="WindowBackdrops.Current"/> asks for, and paints the background view
    /// given to <see cref="ApplyBackdrop(Window, Control)"/>, if any. A Main Window paints its own background from
    /// its background choice.
    /// </summary>
    public static void ApplyBackdrop(Window window)
    {
        var backdrop = WindowBackdrops.Current;
        window.Classes.Set(BackdropNoneClass, backdrop == WindowBackdrop.None);
        window.Classes.Set(BackdropTransparentClass, backdrop == WindowBackdrop.Transparent);
        window.Classes.Set(BackdropMicaClass, backdrop == WindowBackdrop.Mica);
        window.Classes.Set(BackdropLightClass, CurrentTheme is Theme.Light);

        if (!ToolWindowBackgrounds.TryGetValue(window, out var background))
        {
            return;
        }

        background.Override?.Dispose();
        background.Override = null;
        if (WindowBackdrops.HasEffect(backdrop) || BackgroundPropertyOf(background.View) is not { } property)
        {
            return;
        }

        // Above the local value, so what the view sets for itself (a theme resource, or the glass or light
        // theme's brush from code) stays underneath and comes back when a backdrop material is chosen again
        background.Override = background.View.SetValue(property, BackgroundManager.GetToolWindowBg(),
            BindingPriority.Animation);
    }

    private static StyledProperty<IBrush?>? BackgroundPropertyOf(Control control) => control switch
    {
        TemplatedControl => TemplatedControl.BackgroundProperty,
        Panel => Panel.BackgroundProperty,
        Border => Border.BackgroundProperty,
        _ => null
    };

    /// <summary>
    /// Sets the window backdrop for every open window. Windows opened later read the setting themselves.
    /// </summary>
    public static void SetBackdrop(WindowBackdrop backdrop)
    {
        WindowBackdrops.Write(Settings.Theme, backdrop);
        RefreshBackdrops();
    }

    /// <summary>
    /// Applies the backdrop again to every open window, for a change of the backdrop or of the theme that tints it.
    /// </summary>
    private static void RefreshBackdrops()
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            return;
        }

        foreach (var window in desktop.Windows)
        {
            ApplyBackdrop(window);
            if (window is MainWindow { DataContext: MainWindowViewModel vm })
            {
                // Its Transparent background choice depends on the backdrop and the theme
                BackgroundManager.Repaint(vm.WindowSettings);
            }
        }
    }
}
