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
}
