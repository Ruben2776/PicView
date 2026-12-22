using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;

namespace PicView.Tests.ColorManagement;

/// <summary>
/// Text in the light theme reads on the surfaces it is shown on: at least 4.5:1, the WCAG AA contrast for body text.
/// </summary>
[Collection("Sequential")]
public class LightThemeContrastTests
{
    private const double MinimumContrast = 4.5;

    [AvaloniaTheory]
    [InlineData("MainTextColor", "WindowFallbackColor")]
    [InlineData("MainTextColor", "WindowMainBackgroundColor")]
    [InlineData("MainTextColor", "MenuItemHoverBackground")]
    [InlineData("MainTextColor", "ToolWindowFooterBackground")]
    [InlineData("MainTextColor", "TabItemUnSelectedBackground")]
    [InlineData("MainTextColorFaded", "WindowMainBackgroundColor")]
    [InlineData("MainTextColorFaded", "TextBoxBackgroundColor")]
    [InlineData("MainTextColorFaded", "TextBoxDisabledBackgroundColor")]
    [InlineData("NeutralHoverForegroundColor", "BottomBarButtonHoverBackground")]
    [InlineData("NeutralHoverForegroundColor", "ToolWindowButtonHover")]
    [InlineData("TitleBarForeground", "TitleBarBackgroundColor")]
    [InlineData("StartUpMenuForeground", "StartUpMenuBackgroundNoTransparency")]
    [InlineData("ContextMenuForegroundColor", "ContextMenuBackgroundColor")]
    [InlineData("AboutForegroundColor", "NoisyTexture")]
    public void Text_OnItsSurface_IsReadable(string text, string surface)
    {
        // Surfaces that let a little of the desktop through are measured without it
        var contrast = Contrast(LightColor(text), LightColor(surface));

        Assert.True(contrast >= MinimumContrast, $"{text} on {surface} is {contrast:F1}:1");
    }

    private static Color LightColor(string key)
    {
        Assert.True(Application.Current!.TryGetResource(key, ThemeVariant.Light, out var value), key);
        return Assert.IsType<Color>(value);
    }

    private static double Contrast(Color a, Color b)
    {
        var first = Luminance(a);
        var second = Luminance(b);
        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }

    private static double Luminance(Color color)
    {
        return 0.2126 * ToLinear(color.R) + 0.7152 * ToLinear(color.G) + 0.0722 * ToLinear(color.B);

        static double ToLinear(byte channel)
        {
            var c = channel / 255.0;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
    }
}
