using PicView.Core.IPlatform;
using PicView.Core.Update;

namespace PicView.Tests.Update;

public sealed class UpdateManagerTests : IDisposable
{
    private const string Primary = "https://picview.org/update.json";
    private const string Fallback = "https://picview.netlify.app/update.json";
    private readonly string _folder = Directory.CreateTempSubdirectory("PicViewUpdate_").FullName;
    private readonly RecordingUpdate _platform = new();
    private readonly List<string> _requests = [];

    public void Dispose() => Directory.Delete(_folder, true);

    [Theory]
    [InlineData("5.9.9.9", false)]
    [InlineData("6.0.0.0", false)]
    [InlineData("6.0.0.1", true)]
    public async Task Check_OnlyANewerManifestVersionStartsAnUpdate(string version, bool expected)
    {
        var result = await CheckAsync($$"""{"Version":"{{version}}"}""");

        Assert.Equal([Primary], _requests);
        Assert.Equal(expected, result);
        if (expected)
        {
            var update = Assert.Single(_platform.Updates);
            Assert.Equal(version, update.Info.Version);
            Assert.Equal(_folder, update.Folder);
        }
        else
        {
            Assert.Empty(_platform.Updates);
        }
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"Version":"not a version"}""")]
    public async Task Check_InvalidManifest_DoesNotStartAnUpdate(string manifest)
    {
        Assert.False(await CheckAsync(manifest));
        Assert.Equal([Primary], _requests);
        Assert.Empty(_platform.Updates);
    }

    [Fact]
    public async Task Check_BothDownloadsFail_DoesNotStartAnUpdate()
    {
        Assert.False(await CheckAsync(null));
        Assert.Equal([Primary, Fallback], _requests);
        Assert.Empty(_platform.Updates);
    }

    [Fact]
    public async Task Check_PrimaryUnavailable_UsesTheFallbackManifest()
    {
        Assert.True(await CheckAsync(null, """{"Version":"7.0.0.0"}"""));
        Assert.Equal([Primary, Fallback], _requests);
        Assert.Equal("7.0.0.0", Assert.Single(_platform.Updates).Info.Version);
    }

    private Task<bool> CheckAsync(string? primary, string? fallback = null) =>
        UpdateManager.UpdateCurrentVersion(_platform, new Version(6, 0, 0, 0), _folder, async (url, destination) =>
        {
            _requests.Add(url);
            var manifest = _requests.Count == 1 ? primary : fallback;
            if (manifest is null)
            {
                return false;
            }

            await File.WriteAllTextAsync(destination, manifest, TestContext.Current.CancellationToken)
                .ConfigureAwait(false);
            return true;
        });

    private sealed class RecordingUpdate : IPlatformSpecificUpdate
    {
        public List<(UpdateInfo Info, string Folder)> Updates { get; } = [];

        public Task HandlePlatformUpdate(UpdateInfo updateInfo, string tempPath)
        {
            Updates.Add((updateInfo, tempPath));
            return Task.CompletedTask;
        }
    }
}
