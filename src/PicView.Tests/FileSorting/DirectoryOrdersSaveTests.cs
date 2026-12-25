using PicView.Core.Config;
using PicView.Core.FileSorting;
using PicView.Core.Models;
using PicView.Core.ViewModels;

namespace PicView.Tests.FileSorting;

/// <summary>
/// A sort that changes the Default File Order saves it at once (ADR-0058).
/// </summary>
[Collection("Sequential")]
public class DirectoryOrdersSaveTests
{
    private int _saves;

    public DirectoryOrdersSaveTests()
    {
        SetDefaults();
        Settings.Sorting.SortPreference = (int)SortFilesBy.Name;
        Settings.Sorting.Ascending = true;
    }

    private ValueTask<bool> CountingSave()
    {
        _saves++;
        return ValueTask.FromResult(true);
    }

    private DirectoryOrders Orders() => new(save: new CoalescedSave(CountingSave));

    [Fact]
    public async Task SortAsync_AnotherDefault_StoresItAndSavesOnce()
    {
        await Orders().SortAsync(null, new FileOrder(SortFilesBy.FileSize, false));

        Assert.Equal((int)SortFilesBy.FileSize, Settings.Sorting.SortPreference);
        Assert.False(Settings.Sorting.Ascending);
        Assert.Equal(1, _saves);
    }

    [Fact]
    public async Task SortAsync_TheDefaultItHas_SavesNothing()
    {
        await Orders().SortAsync(null, DirectoryOrders.Default, reshuffle: true);

        Assert.Equal(0, _saves);
    }

    [Fact]
    public async Task SetAsync_AnOrderFromTheFileManager_SavesNothing()
    {
        await Orders().SetAsync(null, new FileOrder(SortFilesBy.FileSize, true));

        Assert.Equal((int)SortFilesBy.Name, Settings.Sorting.SortPreference);
        Assert.Equal(0, _saves);
    }

    [Fact]
    public async Task SortAsync_BeforeTheSettingsAreMade_SavesAndMakesNone()
    {
        var core = new CoreViewModel(null, _ => new ImageModel(), saveSettings: CountingSave);
        var orders = new DirectoryOrders(save: core.SettingsSave);

        await orders.SortAsync(null, new FileOrder(SortFilesBy.FileSize, true));

        Assert.Equal(1, _saves);
        Assert.False(core.AppSettings.IsActive);
    }
}
