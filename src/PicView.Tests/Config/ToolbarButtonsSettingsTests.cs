using System.Text.Json;
using PicView.Core.Config;

namespace PicView.Tests.Config;

public class ToolbarButtonsSettingsTests
{
    [Fact]
    public void ToolbarButtons_Default_IsNotWritten()
    {
        var json = JsonSerializer.Serialize(new UIProperties(), SettingsGenerationContext.Default.UIProperties);

        Assert.DoesNotContain(nameof(UIProperties.ToolbarButtons), json);
    }

    [Fact]
    public void ToolbarButtons_Set_StaysInOrderAfterSavingAndLoading()
    {
        var properties = new UIProperties { ToolbarButtons = [ToolbarButtonIds.Next, ToolbarButtonIds.Open] };

        var json = JsonSerializer.Serialize(properties, SettingsGenerationContext.Default.UIProperties);
        var loaded = JsonSerializer.Deserialize(json, SettingsGenerationContext.Default.UIProperties);

        Assert.Equal([ToolbarButtonIds.Next, ToolbarButtonIds.Open], loaded!.ToolbarButtons);
    }

    [Fact]
    public void IsDefault_OnlyForTheDefaultOrder()
    {
        Assert.True(ToolbarButtonIds.IsDefault(ToolbarButtonIds.Default.ToArray()));
        Assert.False(ToolbarButtonIds.IsDefault(ToolbarButtonIds.Default.AsSpan(1)));
    }

    [Fact]
    public void All_HasEveryIdOnce()
    {
        Assert.Equal(41, ToolbarButtonIds.All.Length);
        Assert.Equal(ToolbarButtonIds.All.Length, ToolbarButtonIds.All.Distinct(StringComparer.Ordinal).Count());
        Assert.All(ToolbarButtonIds.Default, id => Assert.Contains(id, ToolbarButtonIds.All));
    }

    [Fact]
    public void NotShown_KeepsAllOrder_AndSkipsShown()
    {
        var result = ToolbarButtonIds.NotShown([ToolbarButtonIds.Next, ToolbarButtonIds.Open]);

        Assert.DoesNotContain(ToolbarButtonIds.Open, result);
        Assert.DoesNotContain(ToolbarButtonIds.Next, result);
        Assert.Equal(ToolbarButtonIds.All.Length - 2, result.Length);
        Assert.Equal(ToolbarButtonIds.ZoomOut, result[0]);
    }

    [Fact]
    public void NotShown_IgnoresUnknownIds()
    {
        Assert.Equal(ToolbarButtonIds.All, ToolbarButtonIds.NotShown(["Removed"]));
    }
}
