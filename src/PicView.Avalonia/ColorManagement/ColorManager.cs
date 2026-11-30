using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using PicView.Core.ColorHandling;
using PicView.Core.DebugTools;

namespace PicView.Avalonia.ColorManagement;

/// <summary>
/// Manages accent colors based on the selected color theme.
/// </summary>
public static class ColorManager
{
    // Color definitions for each theme
    private static readonly Dictionary<int, ThemeColors> ThemeColorMap = new()
    {
        [(int)ColorOptions.Blue] = new ThemeColors(
            Color.FromRgb(225, 210, 80),
            Color.FromRgb(255, 240, 90),
            Color.FromRgb(26, 140, 240),
            Color.FromArgb(242, 66, 163, 249)
        ),
        [(int)ColorOptions.Pink] = new ThemeColors(
            Color.FromRgb(250, 180, 38),
            Color.FromRgb(255, 237, 38),
            Color.FromRgb(255, 53, 197),
            Color.FromArgb(230, 255, 98, 210)
        ),
        [(int)ColorOptions.Orange] = new ThemeColors(
            Color.FromRgb(184, 172, 17),
            Color.FromRgb(248, 175, 60),
            Color.FromRgb(219, 91, 61),
            Color.FromArgb(242, 245, 121, 57)
        ),
        [(int)ColorOptions.Ruby] = new ThemeColors(
            Color.FromRgb(254, 172, 150),
            Color.FromRgb(209, 237, 93),
            Color.FromRgb(255, 32, 110),
            Color.FromArgb(242, 255, 80, 140)
        ),
        [(int)ColorOptions.Red] = new ThemeColors(
            Color.FromRgb(250, 192, 92),
            Color.FromRgb(250, 192, 92),
            Color.FromRgb(249, 17, 16),
            Color.FromArgb(242, 249, 61, 60)
        ),
        [(int)ColorOptions.Teal] = new ThemeColors(
            Color.FromRgb(254, 172, 150),
            Color.FromRgb(254, 172, 150),
            Color.FromRgb(68, 161, 160),
            Color.FromArgb(242, 77, 195, 194)
        ),
        [(int)ColorOptions.Raspberry] = new ThemeColors(
            Color.FromRgb(228, 209, 17),
            Color.FromRgb(228, 209, 17),
            Color.FromRgb(181, 69, 126),
            Color.FromArgb(242, 201, 100, 156)
        ),
        [(int)ColorOptions.Golden] = new ThemeColors(
            Color.FromRgb(226, 180, 224),
            Color.FromRgb(255, 253, 42),
            Color.FromRgb(254, 169, 85),
            Color.FromArgb(242, 249, 187, 125)
        ),
        [(int)ColorOptions.Purple] = new ThemeColors(
            Color.FromRgb(226, 141, 223),
            Color.FromRgb(237, 184, 135),
            Color.FromRgb(151, 56, 235),
            Color.FromArgb(242, 194, 95, 255)
        ),
        [(int)ColorOptions.Cyan] = new ThemeColors(
            Color.FromRgb(215, 200, 70),
            Color.FromRgb(255, 253, 66),
            Color.FromRgb(27, 161, 226),
            Color.FromArgb(242, 89, 186, 233)
        ),
        [(int)ColorOptions.Magenta] = new ThemeColors(
            Color.FromRgb(226, 141, 223),
            Color.FromRgb(255, 237, 38),
            Color.FromRgb(230, 139, 238),
            Color.FromArgb(242, 255, 108, 212)
        ),
        [(int)ColorOptions.Emerald] = new ThemeColors(
            Color.FromRgb(255, 253, 42),
            Color.FromRgb(255, 253, 42),
            Color.FromRgb(0, 114, 0),
            Color.FromArgb(242, 50, 164, 50)
        )
    };

    /// <summary>
    /// Gets the logo accent color based on the current color theme.
    /// </summary>
    public static Color LogoAccentColor => GetThemeColors().GetLogoColor(Settings.Theme.Dark);

    /// <summary>
    /// Gets the secondary accent color based on the current color theme.
    /// A brighter shade of the primary accent color.
    /// </summary>
    public static Color SecondaryAccentColor => GetThemeColors().Secondary;

    /// <summary>
    /// Gets the primary accent color based on the current color theme.
    /// </summary>
    public static Color PrimaryAccentColor => GetThemeColors().Primary;

    /// <summary>
    /// Gets the color set for the current theme
    /// </summary>
    private static ThemeColors GetThemeColors() =>
        ThemeColorMap.TryGetValue(Settings.Theme.ColorTheme, out var colors) ? colors : ThemeColorMap[0];

    /// <summary>
    /// Updates the accent colors in the application resources based on the selected color theme.
    /// </summary>
    /// <param name="colorTheme">The color theme index to apply.</param>
    public static void UpdateAccentColors(int colorTheme)
    {
        Settings.Theme.ColorTheme = colorTheme;

        var primaryBrush = new SolidColorBrush(PrimaryAccentColor);
        var secondaryBrush = new SolidColorBrush(SecondaryAccentColor);
        var logoAccentBrush = new SolidColorBrush(LogoAccentColor);

        // Calculate the contrasting text color based on the PrimaryAccentColor
        var accentForegroundBrush = new SolidColorBrush(GetContrastingForegroundColor(PrimaryAccentColor));

        // Update application resources with the new brushes
        UpdateResourceIfExists("AccentColor", primaryBrush);
        UpdateResourceIfExists("SecondaryAccentColor", secondaryBrush);
        UpdateResourceIfExists("LogoAccentColor", logoAccentBrush);
    
        // Push the dynamic foreground brush to the application resources
        UpdateResourceIfExists("AccentForegroundBrush", accentForegroundBrush);
    }

    /// <summary>
    /// Updates a resource if it exists in the application resources
    /// </summary>
    private static void UpdateResourceIfExists(string resourceKey, object value)
    {
        if (Application.Current.TryGetResource(resourceKey, Application.Current.RequestedThemeVariant, out _))
        {
            Application.Current.Resources[resourceKey] = value;
        }
    }

    /// <summary>
    /// Represents a set of colors for a theme
    /// </summary>
    [StructLayout(LayoutKind.Auto)]
    private readonly struct ThemeColors(
        Color logoLight,
        Color logoDark,
        Color primary,
        Color secondary)
    {
        private Color LogoLight { get; } = logoLight;
        private Color LogoDark { get; } = logoDark;
        public Color Primary { get; } = primary;
        public Color Secondary { get; } = secondary;

        /// <summary>
        /// Gets the appropriate logo color based on dark mode setting
        /// </summary>
        public Color GetLogoColor(bool isDarkMode) => isDarkMode ? LogoDark : LogoLight;
    }

    public static Color GetColor(int color) => ThemeColorMap.TryGetValue(color, out var colors) ? colors.Primary : default;

    /// <summary>
    /// Below this OKLab chroma an accent is grey, which no color theme is, so it matches Blue.
    /// </summary>
    private const double MinAccentChroma = 0.04;

    /// <summary>
    /// How much a difference in lightness counts against one in hue and chroma. Less, as system accents are often
    /// darker than the color themes' own.
    /// </summary>
    private const double LightnessWeight = 0.5;

    /// <summary>
    /// Gets the color theme that is closest to the system accent color, when the platform reports one.
    /// </summary>
    /// <param name="colorTheme">The closest color theme index.</param>
    /// <returns><see langword="false"/> when the platform has no accent color to read.</returns>
    public static bool TryGetSystemColorTheme(out int colorTheme)
    {
        colorTheme = Settings.Theme.ColorTheme;
        try
        {
            if (Application.Current?.PlatformSettings?.GetColorValues() is not { } values)
            {
                return false;
            }

            colorTheme = GetClosestColorTheme(values.AccentColor1);
            return true;
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(ColorManager), nameof(TryGetSystemColorTheme), e);
            return false;
        }
    }

    /// <summary>
    /// Gets the color theme whose primary accent looks closest to <paramref name="accent"/>, compared in OKLab.
    /// </summary>
    public static int GetClosestColorTheme(Color accent)
    {
        var target = OkLab.From(accent);
        if (target.Chroma < MinAccentChroma)
        {
            return (int)ColorOptions.Blue;
        }

        var closest = (int)ColorOptions.Blue;
        var shortest = double.MaxValue;
        foreach (var (colorTheme, colors) in ThemeColorMap)
        {
            var distance = target.DistanceTo(OkLab.From(colors.Primary));
            if (distance < shortest)
            {
                shortest = distance;
                closest = colorTheme;
            }
        }

        return closest;
    }

    /// <summary>
    /// A color in OKLab, where the distance between two colors follows how different they look.
    /// </summary>
    [StructLayout(LayoutKind.Auto)]
    private readonly record struct OkLab(double L, double A, double B)
    {
        public double Chroma => Math.Sqrt(A * A + B * B);

        /// <summary>
        /// The squared distance, which is enough to compare.
        /// </summary>
        public double DistanceTo(OkLab other)
        {
            var l = (L - other.L) * LightnessWeight;
            var a = A - other.A;
            var b = B - other.B;
            return l * l + a * a + b * b;
        }

        public static OkLab From(Color color)
        {
            var r = ToLinear(color.R);
            var g = ToLinear(color.G);
            var b = ToLinear(color.B);

            var l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
            var m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
            var s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);

            return new OkLab(
                0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s,
                1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s,
                0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s);
        }

        private static double ToLinear(byte channel)
        {
            var c = channel / 255.0;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
    }

    /// <summary>
    /// Calculates the relative luminance of a color and returns a contrasting foreground color (White or Soft Black).
    /// </summary>
    public static Color GetContrastingForegroundColor(Color bg)
    {
        // Relative luminance calculation based on sRGB
        var luminance = (0.299 * bg.R + 0.587 * bg.G + 0.114 * bg.B) / 255.0;
    
        // Return a soft black for light/bright backgrounds, white for dark ones
        return luminance > 0.55 ? Color.FromRgb(28, 28, 28) : Colors.White;
    }
}