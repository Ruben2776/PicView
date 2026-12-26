using PicView.Core.FileAssociations;
using PicView.Core.ViewModels;

namespace PicView.Tests;

[Collection("Sequential")]
public sealed class FileAssociationsViewModelTests
{
    private readonly FakeService _service = new();

    public FileAssociationsViewModelTests()
    {
        SetDefaults();
        FileAssociationManager.Initialize(_service);
    }

    [Fact]
    public void Constructor_ListsWhatItIsGiven()
    {
        using var viewModel = new FileAssociationsViewModel(FileAssociationManager.FileTypes);

        Assert.Equal([".png", ".gif", ".bmp"], Items(viewModel).Select(item => item.Extension));
        Assert.Equal([true, null, true], Items(viewModel).Select(item => item.IsSelected.Value));
    }

    [Fact]
    public void Reset_ShowsWhatHoldsNow()
    {
        using var viewModel = new FileAssociationsViewModel(FileAssociationManager.FileTypes);
        Items(viewModel)[0].IsSelected.Value = false;
        Items(viewModel)[1].IsSelected.Value = true;
        _service.Associated.Remove(".bmp");

        viewModel.ResetCommand!.Execute(default);

        Assert.Equal([true, null, null], Items(viewModel).Select(item => item.IsSelected.Value));
    }

    [Fact]
    public async Task SetFileAssociations_LeavesAloneWhatWasNeverChosen()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows asks for administrator rights first");
        using var viewModel = new FileAssociationsViewModel(FileAssociationManager.FileTypes);
        Items(viewModel)[0].IsSelected.Value = false;

        Assert.True(await FileAssociationProcessor.SetFileAssociations(viewModel.FileTypeGroups));

        Assert.Equal(["-.png", "+.bmp"], _service.Changes);
    }

    [Fact]
    public void FileTypes_AServiceWithoutItsOwn_AreTheCommonOnes()
    {
        FileAssociationManager.Initialize(new PlainService());

        Assert.True(FileAssociationManager.IsAvailable);
        Assert.Equal(FileTypeGroupHelper.GetFileTypes().Select(group => group.FileTypes.Count),
            FileAssociationManager.FileTypes().Select(group => group.FileTypes.Count));
    }

    private static FileTypeItem[] Items(FileAssociationsViewModel viewModel) =>
        viewModel.FileTypeGroups.SelectMany(group => group.FileTypes).ToArray();

    private class PlainService : IFileAssociationService
    {
        public HashSet<string> Associated { get; } = [".png", ".bmp"];
        public List<string> Changes { get; } = [];

        public Task<bool> RegisterFileAssociation(string extension, string description)
        {
            Changes.Add("+" + extension);
            return Task.FromResult(true);
        }

        public Task<bool> UnregisterFileAssociation(string extension)
        {
            Changes.Add("-" + extension);
            return Task.FromResult(true);
        }

        public Task<bool> IsFileAssociated(string extension) => Task.FromResult(Associated.Contains(extension));
    }

    private sealed class FakeService : PlainService, IFileAssociationService
    {
        public IReadOnlyList<FileTypeGroup> FileTypes() =>
        [
            new("Common", [Item("PNG", ".png"), Item("GIF", ".gif")]),
            new("Others", [Item("Bitmap", ".bmp")])
        ];

        private FileTypeItem Item(string description, string extension) =>
            new(description, [extension], Associated.Contains(extension) ? true : null);
    }
}
