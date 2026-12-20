using PicView.Core.Config;
using PicView.Core.IPlatform;
using PicView.Core.Localization;
using PicView.Core.Update;
using R3;

namespace PicView.Core.ViewModels;

public class AboutViewModel : IDisposable
{
    private DisposableBag _disposables;
    public BindableReactiveProperty<bool> IsLoading { get; } = new(false);
    public BindableReactiveProperty<bool> IsHitTestVisible { get; } = new(true);
    public BindableReactiveProperty<double> WindowOpacity { get; } = new(1);
    public BindableReactiveProperty<string?> UpdateStatusText { get; } = new();

    public BindableReactiveProperty<bool> IsUpdateAvailable { get; } = new(true);
    public BindableReactiveProperty<string?> UpdateVersionNumber { get; } = new (VersionHelper.GetCurrentVersion(), StringComparer.OrdinalIgnoreCase);

    private readonly Func<Task<bool>> _checkForUpdate;

    public AboutViewModel(IPlatformSpecificUpdate update) : this(() => UpdateManager.UpdateCurrentVersion(update))
    {
    }

    internal AboutViewModel(Func<Task<bool>> checkForUpdate)
    {
        _checkForUpdate = checkForUpdate;
        UpdateCommand = new ReactiveCommand(UpdateCurrentVersion);
        _disposables.Add(UpdateCommand);
        _disposables.Add(UpdateStatusText);
        _disposables.Add(IsUpdateAvailable);
        _disposables.Add(UpdateVersionNumber);
        _disposables.Add(IsLoading);
        _disposables.Add(IsHitTestVisible);
        _disposables.Add(WindowOpacity);
    }
    
    
    public ReactiveCommand UpdateCommand { get; }

    public async ValueTask UpdateCurrentVersion() => 
        await UpdateCurrentVersion(unit: default, cancellationToken: CancellationToken.None).ConfigureAwait(false);
    public async ValueTask UpdateCurrentVersion(Unit unit, CancellationToken cancellationToken)
    {
        try
        {
            IsLoading.Value = true;
            IsHitTestVisible.Value = false;
            WindowOpacity.Value = 0.2;
            IsUpdateAvailable.Value = await _checkForUpdate().ConfigureAwait(false);
            if (!IsUpdateAvailable.Value)
            {
                UpdateStatusText.Value = TranslationManager.Translation.NoUpdateFound;
            }
        }
        finally
        {
            IsLoading.Value = false;
            IsHitTestVisible.Value = true;
            WindowOpacity.Value = 1;
        }
    }
    
    public void Dispose()
    {
        _disposables.Dispose();
        _disposables.Clear();
        GC.SuppressFinalize(this);
    }
}