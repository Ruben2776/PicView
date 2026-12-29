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
using R3;

namespace PicView.Avalonia.ColorManagement;
public static class ThemeManager
{
    /// <summary>
    /// Shows the theme the settings record holds, with its accent colors and backdrops.
    /// </summary>
    public static void ApplyTheme()
    {
        // StyleInclude breaks trimming and AOT
        Application.Current.RequestedThemeVariant =
            CurrentTheme is ThemeChoice.Dark ? ThemeVariant.Dark : ThemeVariant.Light;

        ColorManager.UpdateAccentColors();
        ApplyBackdrops();
    }

    private static ThemeChoice CurrentTheme => ThemeChoices.Of(Settings.Theme);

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
    /// The style class, styled in the Window theme, that paints a window the desktop made see-through in place of what
    /// its backdrop asks for (<see cref="IsSeeThroughInstead"/>).
    /// </summary>
    public const string BackdropMissingClass = "backdrop-missing";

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
    /// What is painted behind the content of each window that was given a backdrop. Weak, so a closed window is not kept.
    /// </summary>
    private static readonly ConditionalWeakTable<Window, WindowBackground> WindowBackgrounds = new();

    private sealed class WindowBackground
    {
        /// <summary>
        /// The view a tool window paints its background with; null for a Main Window.
        /// </summary>
        public Control? View { get; set; }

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
        var background = BackgroundOf(window);
        background.Override?.Dispose();
        background.Override = null;
        background.View = view;
        ApplyBackdrop(window);
    }

    private static WindowBackground BackgroundOf(Window window)
    {
        if (WindowBackgrounds.TryGetValue(window, out var known))
        {
            return known;
        }

        var background = new WindowBackground();
        WindowBackgrounds.Add(window, background);
        // The backdrop the window really got is known once it has asked the desktop, and told again when that changes
        window.GetPropertyChangedObservable(TopLevel.ActualTransparencyLevelProperty)
            .ToObservable().Subscribe(window, static (_, w) => PaintBackground(w));
        return background;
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
        window.Classes.Set(BackdropLightClass, CurrentTheme is ThemeChoice.Light);
        PaintBackground(window);
    }

    private static void PaintBackground(Window window)
    {
        var isSeeThroughInstead = IsSeeThroughInstead(window);
        window.Classes.Set(BackdropMissingClass, isSeeThroughInstead);

        var background = BackgroundOf(window);
        background.Override?.Dispose();
        background.Override = null;
        // Without a material behind it, a tool window needs a background of its own to be readable
        if (HasBackdropEffect && !isSeeThroughInstead ||
            background.View is not { } view || BackgroundPropertyOf(view) is not { } property)
        {
            return;
        }

        // Above the local value, so what the view sets for itself (a theme resource, or the glass or light
        // theme's brush from code) stays underneath and comes back when a backdrop material is chosen again
        background.Override = view.SetValue(property, BackgroundManager.GetToolWindowBg(),
            BindingPriority.Animation);
    }

    /// <summary>
    /// Whether the desktop gave the window a see-through background in place of the one its backdrop asks for, as Linux
    /// desktops do for the solid one and, where they do not blur, for a material
    /// (<see cref="PicView.Core.IPlatform.IPlatformSpecificService.GivesBackdrops"/>).
    /// </summary>
    private static bool IsSeeThroughInstead(Window window) =>
        WindowBackdrops.Current is not WindowBackdrop.Transparent &&
        window.ActualTransparencyLevel == WindowTransparencyLevel.Transparent &&
        Application.Current?.DataContext is CoreViewModel { PlatformService.GivesBackdrops: false };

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
