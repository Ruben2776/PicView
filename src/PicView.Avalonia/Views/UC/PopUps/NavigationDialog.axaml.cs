using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Core.DebugTools;
using PicView.Core.ViewModels;
using R3;
using PicView.Core.Keybindings;

namespace PicView.Avalonia.Views.UC.PopUps;

public partial class NavigationDialog : AnimatedPopUp
{
    private DisposableBag _disposables;
    public NavigationDialog()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        if (!Settings.Theme.Dark)
        {
            ApplyLightTheme();
        }
    }
    
    private void ApplyLightTheme()
    {
        NextButton.Classes.Remove("MenuItemHover");
        NextButton.Classes.Add("hover");
        
        PrevButton.Classes.Remove("MenuItemHover");
        PrevButton.Classes.Add("hover");

        Next10Button.Classes.Remove("MenuItemHover");
        Next10Button.Classes.Add("hover");
        
        Next100Button.Classes.Remove("MenuItemHover");
        Next100Button.Classes.Add("hover");
        
        Prev10Button.Classes.Remove("MenuItemHover");
        Prev10Button.Classes.Add("hover");
        
        Prev100Button.Classes.Remove("MenuItemHover");
        Prev100Button.Classes.Add("hover");
        
        FirstImageButton.Classes.Remove("MenuItemHover");
        FirstImageButton.Classes.Add("hover");
        
        LastImageButton.Classes.Remove("MenuItemHover");
        LastImageButton.Classes.Add("hover");
        
        NextFolderButton.Classes.Remove("MenuItemHover");
        NextFolderButton.Classes.Add("hover");
        
        PrevFolderButton.Classes.Remove("MenuItemHover");
        PrevFolderButton.Classes.Add("hover");

        NextArchiveButton.Classes.Remove("MenuItemHover");
        NextArchiveButton.Classes.Add("hover");

        PrevArchiveButton.Classes.Remove("MenuItemHover");
        PrevArchiveButton.Classes.Add("hover");
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        Observable.FromEventHandler<RoutedEventArgs>(h => NextButton.Click += h,
                h => NextButton.Click -= h)
            .SubscribeAwait(async (s, c) =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _ = AnimatedClosing();
                });
                var vm = await Dispatcher.UIThread.InvokeAsync(() => DataContext as MainWindowViewModel);

                await vm.WindowTabs.NextFile().ConfigureAwait(false);
            }, DebugHelper.LogError(nameof(Components.ImageViewer), nameof(NextButton)), AwaitOperation.Drop)
            .AddTo(ref _disposables);
        
        Observable.FromEventHandler<RoutedEventArgs>(h => PrevButton.Click += h,
                h => PrevButton.Click -= h)
            .SubscribeAwait(async (s, c) =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _ = AnimatedClosing();
                }); 
                var vm = await Dispatcher.UIThread.InvokeAsync(() => DataContext as MainWindowViewModel);

                await vm.WindowTabs.PrevFile().ConfigureAwait(false);
            }, DebugHelper.LogError(nameof(Components.ImageViewer), nameof(PrevButton)), AwaitOperation.Drop)
            .AddTo(ref _disposables);
        
        Observable.FromEventHandler<RoutedEventArgs>(h => Next10Button.Click += h,
                h => Next10Button.Click -= h)
            .SubscribeAwait(async (_, _) =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _ = AnimatedClosing();
                }); 
                var vm = await Dispatcher.UIThread.InvokeAsync(() => DataContext as MainWindowViewModel);

                await vm.WindowTabs.Next10().ConfigureAwait(false);
            }, DebugHelper.LogError(nameof(Components.ImageViewer), nameof(Next10Button)), AwaitOperation.Drop)
            .AddTo(ref _disposables);
        
        Observable.FromEventHandler<RoutedEventArgs>(h => Next100Button.Click += h,
                h => Next100Button.Click -= h)
            .SubscribeAwait(async (_, _) =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _ = AnimatedClosing();
                }); 
                var vm = await Dispatcher.UIThread.InvokeAsync(() => DataContext as MainWindowViewModel);

                await vm.WindowTabs.Next100().ConfigureAwait(false);
            }, DebugHelper.LogError(nameof(Components.ImageViewer), nameof(Next100Button)), AwaitOperation.Drop)
            .AddTo(ref _disposables);
        
        Observable.FromEventHandler<RoutedEventArgs>(h => Prev10Button.Click += h,
                h => Prev10Button.Click -= h)
            .SubscribeAwait(async (_, _) =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _ = AnimatedClosing();
                }); 
                var vm = await Dispatcher.UIThread.InvokeAsync(() => DataContext as MainWindowViewModel);

                await vm.WindowTabs.Prev10().ConfigureAwait(false);
            }, DebugHelper.LogError(nameof(Components.ImageViewer), nameof(Prev10Button)), AwaitOperation.Drop)
            .AddTo(ref _disposables);
        
        Observable.FromEventHandler<RoutedEventArgs>(h => Prev100Button.Click += h,
                h => Prev100Button.Click -= h)
            .SubscribeAwait(async (_, _) =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _ = AnimatedClosing();
                }); 
                var vm = await Dispatcher.UIThread.InvokeAsync(() => DataContext as MainWindowViewModel);

                await vm.WindowTabs.Prev100().ConfigureAwait(false);
            }, DebugHelper.LogError(nameof(Components.ImageViewer), nameof(PrevFolderButton)), AwaitOperation.Drop)
            .AddTo(ref _disposables);
        
        Observable.FromEventHandler<RoutedEventArgs>(h => FirstImageButton.Click += h,
                h => FirstImageButton.Click -= h)
            .SubscribeAwait(async (_, _) =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _ = AnimatedClosing();
                }); 
                var vm = await Dispatcher.UIThread.InvokeAsync(() => DataContext as MainWindowViewModel);

                await vm.WindowTabs.FirstFile().ConfigureAwait(false);
            }, DebugHelper.LogError(nameof(Components.ImageViewer), nameof(FirstImageButton)), AwaitOperation.Drop)
            .AddTo(ref _disposables);
        
        Observable.FromEventHandler<RoutedEventArgs>(h => LastImageButton.Click += h,
                h => LastImageButton.Click -= h)
            .SubscribeAwait(async (_, _) =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _ = AnimatedClosing();
                }); 
                var vm = await Dispatcher.UIThread.InvokeAsync(() => DataContext as MainWindowViewModel);

                await vm.WindowTabs.LastFile().ConfigureAwait(false);
            }, DebugHelper.LogError(nameof(Components.ImageViewer), nameof(LastImageButton)), AwaitOperation.Drop)
            .AddTo(ref _disposables);
        
        Observable.FromEventHandler<RoutedEventArgs>(h => NextFolderButton.Click += h,
                h => NextFolderButton.Click -= h)
            .SubscribeAwait(async (_, _) =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _ = AnimatedClosing();
                }); 
                var vm = await Dispatcher.UIThread.InvokeAsync(() => DataContext as MainWindowViewModel);

                await vm.ActionRunner.Run(Actions.NextFolder).ConfigureAwait(false);
            }, DebugHelper.LogError(nameof(Components.ImageViewer), nameof(NextFolderButton)), AwaitOperation.Drop)
            .AddTo(ref _disposables);
        
        Observable.FromEventHandler<RoutedEventArgs>(h => PrevFolderButton.Click += h,
                h => PrevFolderButton.Click -= h)
            .SubscribeAwait(async (_, _) =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _ = AnimatedClosing();
                }); 
                var vm = await Dispatcher.UIThread.InvokeAsync(() => DataContext as MainWindowViewModel);

                await vm.ActionRunner.Run(Actions.PrevFolder).ConfigureAwait(false);
            }, DebugHelper.LogError(nameof(Components.ImageViewer), nameof(PrevFolderButton)), AwaitOperation.Drop)
            .AddTo(ref _disposables);


        Observable.FromEventHandler<RoutedEventArgs>(h => NextArchiveButton.Click += h,
                h => NextArchiveButton.Click -= h)
            .SubscribeAwait(async (_, _) =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _ = AnimatedClosing();
                }); 
                var vm = await Dispatcher.UIThread.InvokeAsync(() => DataContext as MainWindowViewModel);

                await vm.ActionRunner.Run(Actions.NextArchive).ConfigureAwait(false);
            }, DebugHelper.LogError(nameof(Components.ImageViewer), nameof(NextArchiveButton)), AwaitOperation.Drop)
            .AddTo(ref _disposables);

        Observable.FromEventHandler<RoutedEventArgs>(h => PrevArchiveButton.Click += h,
                h => PrevArchiveButton.Click -= h)
            .SubscribeAwait(async (_, _) =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _ = AnimatedClosing();
                }); 
                var vm = await Dispatcher.UIThread.InvokeAsync(() => DataContext as MainWindowViewModel);

                await vm.ActionRunner.Run(Actions.PrevArchive).ConfigureAwait(false);
            }, DebugHelper.LogError(nameof(Components.ImageViewer), nameof(PrevArchiveButton)), AwaitOperation.Drop)
            .AddTo(ref _disposables);
    }

    protected override void OnDetachedFromLogicalTree(LogicalTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromLogicalTree(e);
        Loaded -= OnLoaded;
        // Dispose current subscriptions but keep the CompositeDisposable reusable
        _disposables.Dispose();
    }
}