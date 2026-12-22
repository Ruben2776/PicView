using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.Main;
using PicView.Core.DebugTools;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Avalonia.Views.UC.Interactable;

public partial class DateTimePickerButtons : UserControl
{
    /// <summary>
    /// Defines the SelectedDateTime dependency property.
    /// This property is two-way bindable and represents the final selected date and time.
    /// </summary>
    public static readonly StyledProperty<DateTime?> SelectedDateTimeProperty =
        AvaloniaProperty.Register<DateTimePickerButtons, DateTime?>(
            nameof(SelectedDateTime),
            DateTime.Now,
            defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<ICommand?> CommandProperty =
        AvaloniaProperty.Register<IconButton, ICommand?>(nameof(Command));

    public static readonly StyledProperty<object?> CommandParameterProperty =
        AvaloniaProperty.Register<IconButton, object?>(nameof(CommandParameter));

    private IDisposable? _imageChangesSubscription;
    private IInputElement? _focusedBeforeOpening;

    public DateTimePickerButtons()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    public ICommand? Command
    {
        get => GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    public object? CommandParameter
    {
        get => GetValue(CommandParameterProperty);
        set => SetValue(CommandParameterProperty, value);
    }

    /// <summary>
    /// The panel the pop-up opens in. When <c>null</c>, the Image Info view this picker is in.
    /// </summary>
    internal Panel? PopUpHost { get; set; }

    /// <summary>
    /// Signals that the active image or tab changed, which cancels an open pop-up, so accepting never writes to
    /// another file than the one it was opened for. When <c>null</c>, the main window's active tab is watched.
    /// </summary>
    internal Observable<Unit>? ImageChanges { get; set; }

    /// <summary>
    /// The pop-up currently in its host, if any.
    /// </summary>
    internal DateTimePopup? OpenPopup { get; private set; }

    /// <summary>
    /// Gets or sets the selected date and time.
    /// </summary>
    public DateTime? SelectedDateTime
    {
        get => GetValue(SelectedDateTimeProperty);
        set => SetValue(SelectedDateTimeProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property != SelectedDateTimeProperty)
        {
            return;
        }

        if (SelectedDateTime.HasValue)
        {
            DateBox.SelectedDateTime = SelectedDateTime.Value;
        }
        else
        {
            DateBox.SelectedDateTime = null;
        }
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        if (SelectedDateTime.HasValue)
        {
            DateBox.SelectedDateTime = SelectedDateTime.Value;
        }
        else
        {
            DateBox.SelectedDateTime = null;
        }

        PickerButton.Click += OnPickerButtonClick;
        DateBox.KeyUp += DateBoxOnKeyUp;
    }

    private void DateBoxOnKeyUp(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        var enteredDate = DateBox.GetEnteredDateTime();
        if (!enteredDate.HasValue)
        {
            return;
        }

        SelectedDateTime = enteredDate;
        ExecuteCommand();
    }

    protected override void OnDetachedFromLogicalTree(LogicalTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromLogicalTree(e);

        DateBox.KeyUp -= DateBoxOnKeyUp;
        PickerButton.Click -= OnPickerButtonClick;
        OpenPopup?.Cancel();
        ClosePopup();
    }

    private void OnPickerButtonClick(object? sender, RoutedEventArgs e)
    {
        if (OpenPopup is not null)
        {
            return;
        }

        var host = PopUpHost ?? this.FindAncestorOfType<ImageInfoView>()?.PopUpHost;
        if (host is null)
        {
            return;
        }

        // The picker button takes no focus, so this is what had it before the click
        _focusedBeforeOpening = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        var popup = new DateTimePopup(SelectedDateTime);
        popup.Accepted += OnPopupAccepted;
        popup.DetachedFromVisualTree += OnPopupDetached;
        _imageChangesSubscription = (ImageChanges ?? ActiveImageChanges())?
            // A tab publishes Shown on the thread that showed the image, often a pool thread
            .Subscribe(popup, static (_, popup) => Dispatcher.UIThread.Post(popup.Cancel),
                DebugHelper.LogError<DateTimePopup>(nameof(DateTimePickerButtons), nameof(ImageChanges)));
        OpenPopup = popup;
        host.Children.Add(popup);
    }

    private Observable<Unit>? ActiveImageChanges()
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return null;
        }

        var activeTab = vm.WindowTabs.ActiveTab;
        return Observable.Merge(
            activeTab.Skip(1).AsUnitObservable(),
            activeTab.Select(static tab => tab.Shown.AsUnitObservable()).Switch());
    }

    private void OnPopupDetached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        ClosePopup();
        // The pop-up had focus. Given back, a second Escape does what it did before the pop-up opened, instead of going
        // on to the main window's keybinds with nothing focused. Posted, since focus is cleared after the focused
        // pop-up has left the tree
        if (_focusedBeforeOpening is { } focused)
        {
            _focusedBeforeOpening = null;
            Dispatcher.UIThread.Post(() => focused.Focus());
        }
    }

    private void ClosePopup()
    {
        _imageChangesSubscription?.Dispose();
        _imageChangesSubscription = null;
        if (OpenPopup is not { } popup)
        {
            return;
        }

        popup.Accepted -= OnPopupAccepted;
        popup.DetachedFromVisualTree -= OnPopupDetached;
        OpenPopup = null;
    }

    /// <summary>
    /// Commits the pop-up's date and time together.
    /// </summary>
    private void OnPopupAccepted(object? sender, EventArgs e)
    {
        if (sender is not DateTimePopup popup)
        {
            return;
        }

        // Picking a year or month in the calendar's header only moves DisplayDate, and clicking a day of another
        // month moves DisplayDate to it, so the shown year and month win, keeping the selected day where it exists
        var displayDate = popup.PartCalendar.DisplayDate;
        var wantedDay = popup.PartCalendar.SelectedDate?.Day ?? SelectedDateTime?.Day ?? DateTime.Today.Day;
        var day = Math.Min(wantedDay, DateTime.DaysInMonth(displayDate.Year, displayDate.Month));
        SelectedDateTime = new DateTime(displayDate.Year, displayDate.Month, day) + popup.Clock.SelectedTime.TimeOfDay;

        ExecuteCommand();
    }

    private void ExecuteCommand()
    {
        if (Command?.CanExecute(CommandParameter) == true)
        {
            Command.Execute(CommandParameter);
        }
    }
}