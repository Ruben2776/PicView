using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;

namespace PicView.Avalonia.CustomControls;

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

    private Flyout? _flyout;
    private DateTimePopup? _popup;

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
        
        _popup = new DateTimePopup();
        _flyout = new Flyout
        {
            Placement = PlacementMode.TopEdgeAlignedRight,
            ShowMode = FlyoutShowMode.Standard,
            Content = _popup
        };
        FlyoutBase.SetAttachedFlyout(PickerButton, _flyout);

        PickerButton.Click += OnPickerButtonClick;
        _popup.Accepted += OnPopupAccepted;
        _popup.Closed += OnPopupClosed;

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
        if (_popup is not null)
        {
            _popup.Accepted -= OnPopupAccepted;
            _popup.Closed -= OnPopupClosed;
        }
    }

    private void OnPickerButtonClick(object? sender, RoutedEventArgs e)
    {
        _popup?.Prime(SelectedDateTime);
        FlyoutBase.ShowAttachedFlyout(PickerButton);
    }

    private void OnPopupClosed(object? sender, EventArgs e) => _flyout?.Hide();

    /// <summary>
    /// Commits the pop-up's date and time together.
    /// </summary>
    private void OnPopupAccepted(object? sender, EventArgs e)
    {
        if (_popup is null)
        {
            return;
        }

        // Picking a year or month in the calendar's header only moves DisplayDate, and clicking a day of another
        // month moves DisplayDate to it, so the shown year and month win, keeping the selected day where it exists
        var displayDate = _popup.PartCalendar.DisplayDate;
        var wantedDay = _popup.PartCalendar.SelectedDate?.Day ?? SelectedDateTime?.Day ?? DateTime.Today.Day;
        var day = Math.Min(wantedDay, DateTime.DaysInMonth(displayDate.Year, displayDate.Month));
        SelectedDateTime = new DateTime(displayDate.Year, displayDate.Month, day) + _popup.Clock.SelectedTime.TimeOfDay;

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