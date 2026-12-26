using PicView.Avalonia.ColorManagement;
using PicView.Avalonia.CustomControls;
using PicView.Core.DebugTools;
using PicView.Core.ViewModels;
using PicView.Core.WindowsNT.Taskbar;
using R3;

namespace PicView.Avalonia.Win32.Views;

public partial class BatchResizeWindow : GenericWindow, IDisposable
{
    private DisposableBag _disposables;
    public BatchResizeWindow()
    {
        InitializeComponent();
        ThemeManager.ApplyBackdrop(this, ResizeView);
        StartUp();
    }

    private void StartUp()
    {
        Loaded += delegate
        {
            if (DataContext is not CoreViewModel core)
            {
                return;
            }

            if (Settings.UIProperties.IsTaskbarProgressEnabled)
            {
                Observable.EveryValueChanged(core.BatchResize.Progress, x => x.CurrentValue)
                    .Skip(1)
                    .Subscribe((Self: this, Core: core), static (d, state) =>
                    {
                        if (state.Core.BatchResize?.Progress is not null &&
                            state.Core.BatchResize.ProgressMaximum?.Value is not null)
                        {
                            state.Self.SetTaskbarProgress((ulong)d,
                                (ulong)state.Core.BatchResize.ProgressMaximum.CurrentValue);
                        }
                    }, DebugHelper.LogError<(BatchResizeWindow Self, CoreViewModel Core)>(
                        nameof(BatchResizeWindow), nameof(core.BatchResize)))
                    .AddTo(ref _disposables);
            }
        };
    }

    private TaskbarProgress? _taskbarProgress;

    private void SetTaskbarProgress(ulong progress, ulong max)
    {
        if (_taskbarProgress is null)
        {
            var handle = TryGetPlatformHandle()?.Handle;

            // Ensure the handle is valid before proceeding
            if (handle == IntPtr.Zero || handle is null)
            {
                return;
            }

            _taskbarProgress = new TaskbarProgress(handle.Value);
        }

        if (progress == max)
        {
            _taskbarProgress.StopProgress();
        }
        else
        {
            _taskbarProgress.SetProgress(progress, max);
        }
    }

    public void Dispose()
    {
       Disposable.Dispose(_disposables);
       _taskbarProgress = null;
       GC.SuppressFinalize(this);
    }
}