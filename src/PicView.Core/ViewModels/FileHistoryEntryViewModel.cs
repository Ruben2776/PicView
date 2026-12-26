using PicView.Core.DebugTools;
using PicView.Core.FileHistory;
using PicView.Core.Thumbnailing;
using R3;

namespace PicView.Core.ViewModels;

public class FileHistoryEntryViewModel : IDisposable 
{
    private MainWindowViewModel _vm = null!;
    public BindableReactiveProperty<string> FilePath { get; } = new();
    public BindableReactiveProperty<string> FileName { get; } = new();
    public BindableReactiveProperty<bool> IsPinned { get; } = new();
    public BindableReactiveProperty<bool> IsCurrentItem { get; } = new(false);
    public BindableReactiveProperty<int> Index { get;  } = new();
    
    public ReactiveCommand<Unit> OpenCommand { get; } = new();
    public ReactiveCommand<Unit> PinCommand { get; } = new();
    public ReactiveCommand<Unit> UnpinCommand { get; } = new();
    public ReactiveCommand<Unit> RemoveCommand { get; } = new();
    
    /// <summary>The height of the thumbnail an entry shows.</summary>
    private const uint ThumbnailHeight = 150;

    /// <summary>
    /// The entry's thumbnail, started the first time it is read and kept for the app, since the entry belongs to no tab.
    /// </summary>
    public Task<object?> GetThumbnail => field ??= LoadThumbnailAsync();

    private async Task<object?> LoadThumbnailAsync()
    {
        var file = new FileInfo(FilePath.CurrentValue);
        if (_vm.WindowTabs.SharedThumbnails is not { } thumbnails || !file.Exists)
        {
            return null;
        }

        return await thumbnails.GetAsync(file, ThumbnailHeight, Thumbnails.AppOwner).ConfigureAwait(false);
    }
    
    public void Initialize(string path, string fileName, bool isPinned, bool isCurrentItem, int index, MainWindowViewModel vm)
    {
        _vm = vm;
        
        FilePath.Value = path;
        FileName.Value = fileName;
        IsPinned.Value = isPinned;
        IsCurrentItem.Value = isCurrentItem;
        Index.Value = index;

        OpenCommand.SubscribeAwait(Open, DebugHelper.LogError(nameof(FileHistoryEntryViewModel), nameof(Open)));
        PinCommand.Subscribe(Pin, DebugHelper.LogError(nameof(FileHistoryEntryViewModel), nameof(Pin)));
        UnpinCommand.Subscribe(Unpin, DebugHelper.LogError(nameof(FileHistoryEntryViewModel), nameof(Unpin)));
        RemoveCommand.Subscribe(Remove, DebugHelper.LogError(nameof(FileHistoryEntryViewModel), nameof(Remove)));
    }

    private async ValueTask Open(Unit unit, CancellationToken cancellationToken)
    {
        if (_vm.ActionRunner is not null)
        {
            await _vm.ActionRunner.OpenPathAsync(FilePath.CurrentValue).ConfigureAwait(false);
        }
    }

    private void Pin(Unit unit)
    {
        IsPinned.Value = true;
        FileHistoryManager.Pin(FilePath.CurrentValue);
        _vm.FileHistory.UpdateHistory();
    }

    private void Unpin(Unit unit)
    {
        IsPinned.Value = false;
        FileHistoryManager.UnPin(FilePath.CurrentValue);
        _vm.FileHistory.UpdateHistory();
    }

    private void Remove(Unit unit)
    {
        FileHistoryManager.Remove(FilePath.CurrentValue);
        _vm.FileHistory.UpdateHistory();
    }
    
    public void Dispose()
    {
        OpenCommand.Dispose();
        PinCommand.Dispose();
        UnpinCommand.Dispose();
        RemoveCommand.Dispose();
        
        FilePath.Dispose();
        FileName.Dispose();
        IsPinned.Dispose();
        IsCurrentItem.Dispose();
        Index.Dispose();
        
        GC.SuppressFinalize(this);
    }
}