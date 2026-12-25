using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using PicView.Avalonia;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.UI;

namespace PicView.Tests.Controls;

[Collection("Sequential")]
public class IconButtonTests
{
    public IconButtonTests()
    {
        SetDefaults();
    }

    private static DrawingImage CreateTestIcon(IBrush initialBrush)
    {
        var geomDrawing = new GeometryDrawing
        {
            Geometry = StreamGeometry.Parse("M 0 0 L 10 10"),
            Pen = new Pen
            {
                Brush = initialBrush,
                Thickness = 2
            }
        };

        var group = new DrawingGroup();
        group.Children.Add(geomDrawing);

        return new DrawingImage { Drawing = group };
    }

    [AvaloniaFact]
    public void IconButton_WithSharedIcon_CreatesPrivateLocalIconCopies()
    {
        var initialBrush = Brushes.Red;
        var sharedIcon = CreateTestIcon(initialBrush);

        var button1 = new IconButton { Icon = sharedIcon };
        var button2 = new IconButton { Icon = sharedIcon };

        Assert.NotNull(button1.LocalIconCopy);
        Assert.NotNull(button2.LocalIconCopy);

        // Clones must not be the original instance
        Assert.NotSame(sharedIcon, button1.LocalIconCopy);
        Assert.NotSame(sharedIcon, button2.LocalIconCopy);

        // Clones must be independent of each other
        Assert.NotSame(button1.LocalIconCopy, button2.LocalIconCopy);

        // Internal DrawingGroups and Pens must be distinct
        var group1 = Assert.IsType<DrawingGroup>(button1.LocalIconCopy.Drawing);
        var group2 = Assert.IsType<DrawingGroup>(button2.LocalIconCopy.Drawing);
        Assert.NotSame(group1, group2);

        var geom1 = Assert.IsType<GeometryDrawing>(group1.Children[0]);
        var geom2 = Assert.IsType<GeometryDrawing>(group2.Children[0]);
        Assert.NotNull(geom1.Pen);
        Assert.NotNull(geom2.Pen);
        Assert.NotSame(geom1.Pen, geom2.Pen);
    }

    [AvaloniaFact]
    public void IconButton_PointerEntered_DoesNotMutateSharedIconOrOtherButton()
    {
        var initialBrush = Brushes.Red;
        var sharedIcon = CreateTestIcon(initialBrush);

        var button1 = new IconButton { Icon = sharedIcon };
        var button2 = new IconButton { Icon = sharedIcon };

        var panel = new StackPanel();
        panel.Children.Add(button1);
        panel.Children.Add(button2);

        var window = new Window { Content = panel };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        // Get pen references
        var sharedPen = ((GeometryDrawing)((DrawingGroup)sharedIcon.Drawing!).Children[0]).Pen!;
        var button2Pen = ((GeometryDrawing)((DrawingGroup)button2.LocalIconCopy!.Drawing!).Children[0]).Pen!;
        var button1Pen = ((GeometryDrawing)((DrawingGroup)button1.LocalIconCopy!.Drawing!).Children[0]).Pen!;

        Assert.Equal(initialBrush, sharedPen.Brush);

        // Hover over button1
        button1.TriggerPointerEntered();
        Dispatcher.UIThread.RunJobs();

        // sharedIcon must remain UNCHANGED
        Assert.Equal(initialBrush, sharedPen.Brush);

        var secondaryColor = UIHelper.GetColor("SecondaryTextColor");

        // button2 must remain UNCHANGED
        var b2Brush = Assert.IsAssignableFrom<ISolidColorBrush>(button2Pen.Brush);
        Assert.NotEqual(secondaryColor, b2Brush.Color);

        // button1's private copy MUST have been updated to secondary text color
        var b1Brush = Assert.IsAssignableFrom<ISolidColorBrush>(button1Pen.Brush);
        Assert.Equal(secondaryColor, b1Brush.Color);

        // Pointer exit button1
        button1.TriggerPointerExited();
        Dispatcher.UIThread.RunJobs();

        // sharedIcon must still be untouched
        Assert.Equal(initialBrush, sharedPen.Brush);
    }

    [AvaloniaFact]
    public void TextIconButton_WithSharedIcon_CreatesPrivateLocalIconCopies()
    {
        var initialBrush = Brushes.Red;
        var sharedIcon = CreateTestIcon(initialBrush);

        var button1 = new TextIconButton { Icon = sharedIcon };
        var button2 = new TextIconButton { Icon = sharedIcon };

        Assert.NotNull(button1.LocalIconCopy);
        Assert.NotNull(button2.LocalIconCopy);

        Assert.NotSame(sharedIcon, button1.LocalIconCopy);
        Assert.NotSame(sharedIcon, button2.LocalIconCopy);
        Assert.NotSame(button1.LocalIconCopy, button2.LocalIconCopy);
    }

    [AvaloniaFact]
    public void IconButton_WithPathData_DisplaysCorrectly()
    {
        var geometry = StreamGeometry.Parse("M 0 0 L 10 10");
        var button = new IconButton
        {
            Data = geometry,
            IconWidth = 16,
            IconHeight = 16
        };

        var window = new Window { Content = button };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(geometry, button.Data);
        Assert.Equal(16, button.IconWidth);
        Assert.Equal(16, button.IconHeight);
    }

    [AvaloniaTheory]
    [InlineData("BottomBarHover")]
    [InlineData("BottomBarToolHover")]
    [InlineData("BottomBarToggleHover")]
    [InlineData("WindowToolButtonHover")]
    [InlineData("ToolButtonHover")]
    public void PointerEntered_NeutralHoverClass_IsDarkInTheLightThemeAndWhiteInTheDark(string hoverClass)
    {
        var icon = CreateTestIcon(Brushes.Red);

        Assert.Equal(Colors.White, HoveredIconColor(ThemeVariant.Dark, new IconButton { Icon = icon, Classes = { hoverClass } }));
        Assert.Equal(Colors.White, HoveredIconColor(ThemeVariant.Dark, new TextIconButton { Icon = icon, Classes = { hoverClass } }));

        var light = HoveredIconColor(ThemeVariant.Light, new IconButton { Icon = icon, Classes = { hoverClass } });
        Assert.Equal(light, HoveredIconColor(ThemeVariant.Light, new TextIconButton { Icon = icon, Classes = { hoverClass } }));
        Assert.True(light.G < 0x40, $"{light} does not read on a light background");
    }

    [AvaloniaFact]
    public void PointerEntered_AccentHoverClass_IsWhiteInTheLightTheme()
    {
        var icon = CreateTestIcon(Brushes.Red);

        Assert.Equal(Colors.White, HoveredIconColor(ThemeVariant.Light, new IconButton { Icon = icon, Classes = { "hover" } }));
        Assert.Equal(Colors.White, HoveredIconColor(ThemeVariant.Light, new TextIconButton { Icon = icon, Classes = { "hover" } }));
    }

    [AvaloniaFact]
    public void PointerEntered_ToggleThatIsOn_IsWhiteInTheLightTheme()
    {
        // On, its background is the accent color, not the neutral shade its hover class gives it while off
        var toggle = new ToggleIconButton
        {
            OnIcon = CreateTestIcon(Brushes.Red), IsOn = true, Classes = { "BottomBarToggleHover" }
        };

        Assert.Equal(Colors.White, HoveredIconColor(ThemeVariant.Light, toggle));
    }

    private static Color HoveredIconColor(ThemeVariant theme, Button button)
    {
        var application = Application.Current!;
        var previousTheme = application.RequestedThemeVariant;
        application.RequestedThemeVariant = theme;
        button.Background = Brushes.Gray;
        var window = new Window { Content = button, Width = 200, Height = 100 };
        window.Show();
        try
        {
            window.MouseMove(new Point(100, 50));
            Dispatcher.UIThread.RunJobs();

            Assert.True(button.IsPointerOver);
            var icon = button is TextIconButton textIconButton
                ? textIconButton.LocalIconCopy
                : ((IconButton)button).LocalIconCopy;
            var pen = ((GeometryDrawing)((DrawingGroup)icon!.Drawing!).Children[0]).Pen!;
            return Assert.IsAssignableFrom<ISolidColorBrush>(pen.Brush).Color;
        }
        finally
        {
            window.Close();
            application.RequestedThemeVariant = previousTheme;
        }
    }
}
