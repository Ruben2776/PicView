using PicView.Core.IPlatform;
using PicView.Core.Localization;
using PicView.Core.Update;
using PicView.Core.ViewModels;

namespace PicView.Tests.Update;

[Collection("Sequential")]
public class AboutViewModelTests
{
    public AboutViewModelTests()
    {
        SetDefaults();
        TranslationManager.Init();
    }

    [Fact]
    public void Constructor_SetsDefaultValues()
    {
        var mockUpdate = new MockPlatformSpecificUpdate();
        using var vm = new AboutViewModel(mockUpdate);

        Assert.False(vm.IsLoading.Value);
        Assert.True(vm.IsHitTestVisible.Value);
        Assert.Equal(1.0, vm.WindowOpacity.Value);
        Assert.True(vm.IsUpdateAvailable.Value);
        Assert.Null(vm.UpdateStatusText.Value);
        Assert.NotNull(vm.UpdateCommand);
    }

    [Fact]
    public void Constructor_SetsVersionNumber()
    {
        var mockUpdate = new MockPlatformSpecificUpdate();
        using var vm = new AboutViewModel(mockUpdate);

        Assert.NotNull(vm.UpdateVersionNumber.Value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UpdateCurrentVersion_WhilePending_DisablesInputUntilCompletion(bool available)
    {
        var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var vm = new AboutViewModel(() => pending.Task);

        var checking = vm.UpdateCurrentVersion().AsTask();
        Assert.True(vm.IsLoading.Value);
        Assert.False(vm.IsHitTestVisible.Value);
        Assert.Equal(0.2, vm.WindowOpacity.Value);

        pending.SetResult(available);
        await checking.WaitAsync(TestContext.Current.CancellationToken);

        Assert.False(vm.IsLoading.Value);
        Assert.True(vm.IsHitTestVisible.Value);
        Assert.Equal(1.0, vm.WindowOpacity.Value);
        Assert.Equal(available, vm.IsUpdateAvailable.Value);
        Assert.Equal(available ? null : TranslationManager.Translation.NoUpdateFound, vm.UpdateStatusText.Value);
    }

    [Fact]
    public void Dispose_DoesNotThrow()
    {
        var mockUpdate = new MockPlatformSpecificUpdate();
        var vm = new AboutViewModel(mockUpdate);

        var exception = Record.Exception(() => vm.Dispose());
        Assert.Null(exception);
    }

    [Fact]
    public void Dispose_CalledMultipleTimes_DoesNotThrow()
    {
        var mockUpdate = new MockPlatformSpecificUpdate();
        var vm = new AboutViewModel(mockUpdate);

        var exception = Record.Exception(() =>
        {
            vm.Dispose();
            vm.Dispose();
        });
        Assert.Null(exception);
    }

    [Fact]
    public void IsUpdateAvailable_DefaultIsTrue()
    {
        var mockUpdate = new MockPlatformSpecificUpdate();
        using var vm = new AboutViewModel(mockUpdate);

        Assert.True(vm.IsUpdateAvailable.Value);
    }

    [Fact]
    public void UpdateStatusText_DefaultIsNull()
    {
        var mockUpdate = new MockPlatformSpecificUpdate();
        using var vm = new AboutViewModel(mockUpdate);

        Assert.Null(vm.UpdateStatusText.Value);
    }

    private class MockPlatformSpecificUpdate : IPlatformSpecificUpdate
    {
        public Task HandlePlatformUpdate(UpdateInfo updateInfo, string tempPath)
        {
            return Task.CompletedTask;
        }
    }
}
