using System.Text.Json;
using System.Text.Json.Nodes;
using PicView.Core.Config;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Tests.Config;

[Collection("Sequential")]
public class ColorSettingsTests
{
    public ColorSettingsTests()
    {
        ObservableSystem.DefaultFrameProvider = new MockFrameProvider();
        SetDefaults();
    }

    [Fact]
    public void Defaults_ColorIsSrgbWithNoProfiles()
    {
        SetDefaults();

        Assert.Equal(ColorTarget.Srgb, Settings!.Color!.Target);
        Assert.Equal("", Settings.Color.CustomProfilePath);
        Assert.Equal("", Settings.Color.ProofProfilePath);
    }

    [Fact]
    public void LoadingSettingsWithoutColorSection_GivesDefaults()
    {
        var json = JsonSerializer.Serialize(GetDefaults(), SettingsGenerationContext.Default.AppSettings);
        var node = JsonNode.Parse(json)!.AsObject();
        Assert.True(node.Remove("Color"));

        var loaded = JsonSerializer.Deserialize(node.ToJsonString(), SettingsGenerationContext.Default.AppSettings);
        var ensured = EnsureSettings(loaded!);

        Assert.Equal(ColorTarget.Srgb, ensured.Color!.Target);
        Assert.Equal("", ensured.Color.CustomProfilePath);
        Assert.Equal("", ensured.Color.ProofProfilePath);
    }

    [Fact]
    public void LoadingSettingsWithNullPathsAndAnUnknownTarget_GivesDefaults()
    {
        var json = JsonSerializer.Serialize(GetDefaults(), SettingsGenerationContext.Default.AppSettings);
        var node = JsonNode.Parse(json)!.AsObject();
        node["Color"] = JsonNode.Parse("""{ "Target": 7, "CustomProfilePath": null, "ProofProfilePath": null }""");

        var loaded = JsonSerializer.Deserialize(node.ToJsonString(), SettingsGenerationContext.Default.AppSettings);
        var ensured = EnsureSettings(loaded!);

        Assert.Equal(ColorTarget.Srgb, ensured.Color!.Target);
        Assert.Equal("", ensured.Color.CustomProfilePath);
        Assert.Equal("", ensured.Color.ProofProfilePath);
    }

    [Fact]
    public void ColorTargetIndex_Change_WritesTheSetting()
    {
        var settings = new GlobalSettingsViewModel(() => ValueTask.FromResult(true));
        settings.InitializeExtraSettings();

        settings.ColorTargetIndex.Value = 2;
        Assert.Equal(ColorTarget.Custom, Settings.Color!.Target);

        settings.ColorTargetIndex.Value = 9;
        Assert.Equal(ColorTarget.Srgb, Settings.Color.Target);
    }

    [Fact]
    public void ProfilePaths_Change_WriteTheSettings()
    {
        var settings = new GlobalSettingsViewModel(() => ValueTask.FromResult(true));
        settings.InitializeExtraSettings();

        settings.CustomProfilePath.Value = "a.icc";
        settings.ProofProfilePath.Value = "b.icc";

        Assert.Equal("a.icc", Settings.Color!.CustomProfilePath);
        Assert.Equal("b.icc", Settings.Color.ProofProfilePath);
    }

    private sealed class MockFrameProvider : FrameProvider
    {
        public override long GetFrameCount() => 0;
        public override void Register(IFrameRunnerWorkItem callback) => callback.MoveNext(0);
    }
}
