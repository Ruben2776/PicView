using System.Text.Json;
using PicView.Core.Comparison;
using PicView.Core.Config;

namespace PicView.Tests.Config;

[Collection("Sequential")]
public class ComparisonSettingsTests : IDisposable
{
    private readonly string _folder =
        Path.Combine(TestConfigRoots.Root, "ComparisonSettingsTests_" + Guid.NewGuid().ToString("N"));

    public ComparisonSettingsTests()
    {
        SetDefaults();
        ComparisonConfig.UseDefaults();
        Directory.CreateDirectory(_folder);
    }

    public void Dispose()
    {
        ComparisonConfig.UseDefaults();
        Directory.Delete(_folder, true);
    }

    private string Write(string json)
    {
        var path = Path.Combine(_folder, "Comparison.json");
        File.WriteAllText(path, json);
        return path;
    }

    [Fact]
    public void Defaults_AreTheComparisonDefaults()
    {
        var c = ComparisonConfig.Settings;
        Assert.Equal(ComparisonMode.Difference, c.Mode);
        Assert.Equal(0.5, c.OverlayOpacity);
        Assert.Equal(0.5, c.SplitRatio);
        Assert.False(c.IsSplitHorizontal);
        Assert.True(c.IsBlinkFast);
        Assert.Equal(1.0, c.BlinkInterval);
        Assert.True(c.IsStretchFill);
        Assert.Equal(ComparisonBarPosition.Bottom, c.BarPosition);
    }

    [Fact]
    public void Load_MissingFile_GivesTheDefaults()
    {
        var loaded = ComparisonConfig.Load(Path.Combine(_folder, "Comparison.json"));
        Assert.Equal(ComparisonMode.Difference, loaded.Mode);
        Assert.Equal(ComparisonBarPosition.Bottom, loaded.BarPosition);
    }

    [Fact]
    public void Load_EmptyOrBrokenFile_GivesTheDefaults()
    {
        Assert.Equal(ComparisonMode.Difference, ComparisonConfig.Load(Write("")).Mode);
        Assert.Equal(ComparisonMode.Difference, ComparisonConfig.Load(Write("{ not json")).Mode);
    }

    [Fact]
    public void Load_KeepsWhatTheFileHolds()
    {
        var loaded = ComparisonConfig.Load(Write("{\"Mode\":5,\"BarPosition\":2,\"OverlayOpacity\":0.25}"));
        Assert.Equal(ComparisonMode.PixelInfo, loaded.Mode);
        Assert.Equal(ComparisonBarPosition.Left, loaded.BarPosition);
        Assert.Equal(0.25, loaded.OverlayOpacity);
    }

    [Fact]
    public void Load_UnknownBarPosition_IsBottom()
    {
        Assert.Equal(ComparisonBarPosition.Bottom, ComparisonConfig.Load(Write("{\"BarPosition\":42}")).BarPosition);
    }

    [Fact]
    public void Load_FileWithByteOrderMark_IsRead()
    {
        var path = Path.Combine(_folder, "Comparison.json");
        File.WriteAllText(path, "{\"Mode\":1}", new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        Assert.Equal(ComparisonMode.Split, ComparisonConfig.Load(path).Mode);
    }

    [Fact]
    public void ComparisonMode_Synced_IsFour() => Assert.Equal(4, (int)ComparisonMode.Synced);

    [Fact]
    public void ComparisonMode_PixelInfo_IsFive() => Assert.Equal(5, (int)ComparisonMode.PixelInfo);

    [Fact]
    public void Settings_HaveNoComparison()
    {
        var json = JsonSerializer.Serialize(SettingsManager.GetDefaults(), SettingsGenerationContext.Default.AppSettings);

        Assert.DoesNotContain("Comparison", json);
        Assert.DoesNotContain("\"IsSideBySide" + "Synced\"", json);
    }

    [Fact]
    public void LoadingSettings_DoesNotReadTheComparisonPreferences()
    {
        ComparisonConfig.Unload();

        SettingsManager.EnsureSettings(
            JsonSerializer.Deserialize("{\"Version\":1}", SettingsGenerationContext.Default.AppSettings)!);
        SetDefaults();

        Assert.False(ComparisonConfig.IsLoaded);
    }
}
