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
    /// <summary>Glass inherits Light's control defaults and supplies its own translucent surfaces.</summary>
    public static ThemeVariant GlassVariant { get; } = new("Glass", ThemeVariant.Light);

    /// <summary>Glass uses light controls even if Dark was selected before it.</summary>
    public static bool IsDark => CurrentVariant == ThemeVariant.Dark;

    private static ThemeVariant CurrentVariant => ThemeChoices.Of(Settings.Theme) switch
    {
        ThemeChoice.Glass => GlassVariant,
        ThemeChoice.Light => ThemeVariant.Light,
        _ => ThemeVariant.Dark
    };

    /// <summary>
    /// Shows the theme the settings record holds, with its accent colors and backdrops.
    /// </summary>
    public static void ApplyTheme()
    {
        Application.Current.RequestedThemeVariant = CurrentVariant;

        ColorManager.UpdateAccentColors();
        ApplyBackdrops();
    }

    /// <summary>
    /// Sets the theme the application starts in, following the system appearance while <c>UseSystemTheme</c> is on.
    /// </summary>
    public static void DetermineTheme(Application application)
    {
        if (Settings.Theme.UseSystemTheme && !Settings.Theme.GlassTheme)
        {
            ApplySystemTheme(application);
            Settings.Theme.UseSystemTheme = false;
        }
        else
        {
            application.RequestedThemeVariant = CurrentVariant;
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
    /// The window style class that selects the light theme's acrylic tint.
    /// </summary>
    public const string BackdropLightClass = "backdrop-light";

    /// <summary>Selects the Glass window tint and the styles for controls inside the window.</summary>
    public const string GlassClass = "glass";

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
    /// <see cref="ApplyBackdrops"/> is called again. Without a backdrop material, <paramref name="view"/> is painted
    /// with <see cref="BackgroundManager.GetToolWindowBg"/>; with one, the view keeps its own background.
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
        var variant = CurrentVariant;
        window.Classes.Set(BackdropLightClass, variant == ThemeVariant.Light);
        window.Classes.Set(GlassClass, variant == GlassVariant);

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
    /// Applies the backdrop again to every open window, for a change of the backdrop or of the theme that tints it.
    /// Windows opened later read the setting themselves.
    /// </summary>
    public static void ApplyBackdrops()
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
