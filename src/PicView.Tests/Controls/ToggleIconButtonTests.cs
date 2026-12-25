using Avalonia.Media;
using PicView.Avalonia.CustomControls;

namespace PicView.Tests.Controls;

[Collection("Sequential")]
public class ToggleIconButtonTests
{
    public ToggleIconButtonTests()
    {
        SetDefaults();
    }

    private static DrawingImage CreateTestIcon() =>
        new() { Drawing = new GeometryDrawing { Geometry = StreamGeometry.Parse("M 0 0 L 10 10") } };

    [AvaloniaFact]
    public void Icon_FollowsIsOn()
    {
        var off = CreateTestIcon();
        var on = CreateTestIcon();
        var button = new ToggleIconButton { OffIcon = off, OnIcon = on };

        Assert.Same(off, button.Icon);
        Assert.DoesNotContain(":on", button.Classes, StringComparer.Ordinal);

        button.IsOn = true;
        Assert.Same(on, button.Icon);
        Assert.Contains(":on", button.Classes, StringComparer.Ordinal);

        button.IsOn = false;
        Assert.Same(off, button.Icon);
        Assert.DoesNotContain(":on", button.Classes, StringComparer.Ordinal);
    }
}
