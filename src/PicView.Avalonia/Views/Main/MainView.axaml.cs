using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using PicView.Avalonia.Crop;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.DragAndDrop;
using PicView.Avalonia.UI;
using PicView.Avalonia.Views.Menu;
using PicView.Avalonia.WindowBehavior;
using PicView.Core.DebugTools;
using PicView.Core.Sizing;
using PicView.Core.ViewModels;
using R3;
using CropControl = PicView.Avalonia.Views.UC.Interactable.CropControl;
using MainWindowViewModel = PicView.Core.ViewModels.MainWindowViewModel;
using NavigableView = PicView.Avalonia.Views.Components.NavigableView;

namespace PicView.Avalonia.Views.Main;

public partial class MainView : UserControl
{
    /// <summary>
    /// Made the first time the view is right-clicked.
    /// </summary>
    private MainContextMenu? _mainContextMenu;

    public MainView()
    {
        InitializeComponent();

        if (OperatingSystem.IsMacOS())
        {
            MoveAltButtonsToTheLeft();
        }
        
        if (!Settings.Theme.Dark)
        {
            AltClose.XButton.BorderThickness = new Thickness(0,0,0,1);
            AltRestore.RestoreButton.BorderThickness = new Thickness(0,0,0,1);
            AltMinimize.XButton.BorderThickness = new Thickness(0,0,0,1);
        }
        
        Loaded += delegate
        {
            AddHandler(DragDrop.DragEnterEvent, DragEnter);
            AddHandler(DragDrop.DragLeaveEvent, DragLeave);
            AddHandler(DragDrop.DropEvent, Drop);

            LostFocus += HandleLostFocus;
            PointerPressed += PointerPressedBehavior;

            MainTabControl.SelectionChanged += MainTabControlOnSelectionChanged;
    
            if (TopLevel.GetTopLevel(this) is not MainWindow mainWindow)
            {
                return;
            }
            mainWindow.Disposables.Add(new HoverFadeButtonHandler(AltButtonsPanel, AltButtonHolder));

            if (DataContext is not MainWindowViewModel vm)
            {
                return;
            }
            // The transparent area around the title buttons must leave the gallery edge reachable.
            mainWindow.Disposables.Add(vm.WindowTabs.ActiveTab
                .Select(static tab => tab.Gallery.Appearance.AsObservable()).Switch()
                .CombineLatest(vm.WindowTabs.IsTabStripShown, static (gallery, tabs) =>
                {
                    var inset = GalleryDockPanel.OverlayInset(gallery);
                    return new Thickness(inset.Left, inset.Top + (tabs ? SizeDefaults.TabHeight : 0), inset.Right, 0);
                })
                .DistinctUntilChanged()
                .ObserveOnUIThreadDispatcher()
                .Subscribe(this, static (margin, self) => self.AltButtonsPanel.Margin = margin,
                    DebugHelper.LogError<MainView>(nameof(MainView), nameof(AltButtonsPanel))));
        };
    }

    /// <summary>
    /// Puts the buttons shown while the interface is hidden at the left, where macOS has its window buttons.
    /// </summary>
    internal void MoveAltButtonsToTheLeft()
    {
        DockPanel.SetDock(AltClose, Dock.Left);
        DockPanel.SetDock(AltMinimize, Dock.Left);
        DockPanel.SetDock(AltRestore, Dock.Left);
        DockPanel.SetDock(AltTitleBorder, Dock.Right);
        AltTitleBorder.BorderThickness = new Thickness(1,0,0,1);
        AltButtonHolder.FlowDirection = FlowDirection.LeftToRight;
    }

    private void MainTabControlOnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        if (e.AddedItems[0] is not TabViewModel tab)
        {
            return;
        }

        vm.WindowTabs.SelectTab(tab);
    }

    private void PointerPressedBehavior(object? sender, PointerPressedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not MainWindow mainWindow)
        {
            return;
        }

        DragAndDropManager.RemoveDragDropView(mainWindow);
        
        if (e.Properties.IsLeftButtonPressed)
        {
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift) && !CropManager.IsCropping(mainWindow))
            {
                WindowFunctions.WindowDragBehavior(mainWindow, e);
            }
        }
        else if (e.Properties.IsRightButtonPressed)
        {
            // A tab of the tab strip shows its own menu
            if (IsOnTabStrip(e.Source))
            {
                return;
            }

            if (DataContext is not MainWindowViewModel vm)
            {
                return;
            }

            var tab = vm.WindowTabs.ActiveTab.CurrentValue;
            var view = tab.CurrentView.Value;
            switch (view)
            {
                case CropControl:
                    return; // Don't show this control's context menu, to not interfere with crop control's context menu
                case NavigableView nav:
                {
                    // The click arrows and hoverbar have their own right-click interaction
                    if (nav.ClickArrowLeft.PolyButton.IsPointerOver || nav.ClickArrowRight.PolyButton.IsPointerOver)
                    {
                        return;
                    }
                    if (nav.HoverBar.BottomBorder.IsPointerOver || nav.GalleryView.IsPointerOver)
                    {
                        return;
                    }
                    break;
                }
            }
            _mainContextMenu ??= new MainContextMenu();
            _mainContextMenu.Open(this);
        }
    }
    
    private bool IsOnTabStrip(object? source)
    {
        var tabItem = (source as Visual)?.FindAncestorOfType<TabItem>(includeSelf: true);
        // Only this window's tab strip: a tab control inside a tab's content has its own tabs
        return tabItem is not null && MainTabControl.IndexFromContainer(tabItem) >= 0;
    }

    /// <summary>
    /// Enables only the tab menu's items that would close a tab: the last tab, the first tab's left and the last tab's
    /// right have nothing to close. Names the sides as the tabs are seen. Run once the menu is open, since a menu has no
    /// tab yet when it opens for the first time.
    /// </summary>
    private void TabContextMenuOpened(object? sender, RoutedEventArgs e)
    {
        if (sender is not ContextMenu { DataContext: TabViewModel tab } menu)
        {
            return;
        }

        var tabs = tab.ParentWindowContext.WindowTabs.Tabs.Value;
        var index = tabs.IndexOf(tab);
        if (index < 0)
        {
            menu.Close();
            return;
        }

        var enabled = new[]
        {
            tabs.Count > 1, // Close
            tabs.Count > 1, // Close other tabs
            index > 0, // Close the tabs before it
            index < tabs.Count - 1 // Close the tabs after it
        };
        for (var i = 0; i < menu.Items.Count && i < enabled.Length; i++)
        {
            if (menu.Items[i] is MenuItem item)
            {
                item.IsEnabled = enabled[i];
            }
        }

        // The tabs before it are to its left, or to its right in a right to left interface
        if (menu.Items is [_, _, MenuItem before, MenuItem after, ..])
        {
            var translation = tab.ParentWindowContext.Translation;
            var isRightToLeft = FlowDirection is FlowDirection.RightToLeft;
            before.Header = (isRightToLeft ? translation.CloseTabsToTheRight : translation.CloseTabsToTheLeft).Value;
            after.Header = (isRightToLeft ? translation.CloseTabsToTheLeft : translation.CloseTabsToTheRight).Value;
        }
    }

    private void HandleLostFocus(object? sender, EventArgs e)
    {
        DragAndDropManager.RemoveDragDropView(TopLevel.GetTopLevel(this) as MainWindow);
    }

    private async ValueTask Drop(object? sender, DragEventArgs e)
    {
        await DragAndDropManager.Drop(e, TopLevel.GetTopLevel(this) as MainWindow).ConfigureAwait(false);
    }
    
    private async ValueTask DragEnter(object? sender, DragEventArgs e)
    {
        await DragAndDropManager.DragEnter(e, TopLevel.GetTopLevel(this) as MainWindow).ConfigureAwait(false);
    }
    
    private void DragLeave(object? sender, DragEventArgs e)
    {
        DragAndDropManager.DragLeave(TopLevel.GetTopLevel(this) as MainWindow);
    }

    private void DragMove(object? sender, PointerPressedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not MainWindow { DataContext: MainWindowViewModel } mainWindow)
        {
            return;
        }
        WindowFunctions.WindowDragAndDoubleClickBehavior(mainWindow, e);
    }
}