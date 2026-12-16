using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;

namespace PicView.Avalonia.Views.UC.Interactable;

/// <summary>
/// A calendar and an analog clock side by side, sharing one cancel and accept bar, so a date and a time of day are
/// picked and committed together. One is made for each opening and leaves its host when it closes.
/// </summary>
public partial class DateTimePopup : AnimatedPopUp
{
    // The calendar's DisplayDateStart: an earlier date would throw when set
    private static readonly DateTime EarliestDate = new(1601, 1, 1);

    private bool _closing;

    public DateTimePopup() : this(null)
    {
    }

    /// <param name="value">The date and time it starts on; <c>null</c> selects no day and starts on today and now.</param>
    public DateTimePopup(DateTime? value)
    {
        InitializeComponent();
        Focusable = true;

        PartCalendar.TemplateApplied += OnCalendarTemplateApplied;

        var date = value?.Date;
        if (date < EarliestDate)
        {
            date = EarliestDate;
        }

        PartCalendar.SelectedDate = date;
        PartCalendar.DisplayDate = date ?? DateTime.Today;
        Clock.SelectedTime = value ?? DateTime.Now;

        AcceptButton.Click += OnAcceptClick;
        CancelButton.Click += OnCancelClick;
        Loaded += OnLoaded;
        // Releasing the right button in it raises ContextRequested, which would open the host's own context menu
        AddHandler(ContextRequestedEvent, OnContextRequested);
    }

    /// <summary>
    /// Raised once when accept is clicked or Enter pressed, before the pop-up closes.
    /// </summary>
    public event EventHandler? Accepted;

    /// <summary>
    /// Closes without accepting.
    /// </summary>
    public void Cancel()
    {
        // Off the UI thread it would mark itself closing and then fail to close, taking no input after
        Dispatcher.UIThread.VerifyAccess();
        if (_closing)
        {
            return;
        }

        _closing = true;
        _ = AnimatedClosing();
    }

    private void Accept()
    {
        // Off the UI thread it would mark itself closing and then fail to close, taking no input after
        Dispatcher.UIThread.VerifyAccess();
        if (_closing)
        {
            return;
        }

        _closing = true;
        Accepted?.Invoke(this, EventArgs.Empty);
        _ = AnimatedClosing();
    }

    private void OnAcceptClick(object? sender, RoutedEventArgs e) => Accept();

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Cancel();

    private static void OnContextRequested(object? sender, ContextRequestedEventArgs e) => e.Handled = true;

    // So Escape and Enter reach it, docked or floating
    private void OnLoaded(object? sender, RoutedEventArgs e) => Focus();

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        switch (e.Key)
        {
            case Key.Escape:
                Cancel();
                e.Handled = true;
                break;
            case Key.Enter:
                Accept();
                e.Handled = true;
                break;
            // The calendar moves its selection with these first; what is left must not scroll Image Info behind it
            case Key.Up or Key.Down or Key.PageUp or Key.PageDown or Key.Home or Key.End:
                e.Handled = true;
                break;
        }
    }

    /// <summary>
    /// The theme's Calendar template centres its content at its natural size and lays the days out in Auto rows
    /// and columns, so its parts are stretched here to fill the calendar's size, matching the clock beside it.
    /// Values set from code outrank the ones the template sets; no colours or borders change.
    /// </summary>
    private void OnCalendarTemplateApplied(object? sender, TemplateAppliedEventArgs e)
    {
        if (e.NameScope.Find<StackPanel>("PART_Root") is { } root)
        {
            root.HorizontalAlignment = HorizontalAlignment.Stretch;
        }

        if (e.NameScope.Find<CalendarItem>("PART_CalendarItem") is not { } item)
        {
            return;
        }

        item.Height = PartCalendar.Height;
        item.TemplateApplied += OnCalendarItemTemplateApplied;
    }

    private static void OnCalendarItemTemplateApplied(object? sender, TemplateAppliedEventArgs e)
    {
        // The first row of the month view holds the day names
        if (e.NameScope.Find<Grid>("PART_MonthView") is { } monthView)
        {
            // The template's unnamed Border around the grids keeps a vertical margin, which would leave a gap
            // above and below the calendar beside the clock
            if (monthView.Parent?.Parent is Border border)
            {
                border.Margin = default;
            }

            monthView.ColumnDefinitions = new ColumnDefinitions("*,*,*,*,*,*,*");
            monthView.RowDefinitions = new RowDefinitions("Auto,*,*,*,*,*,*");
        }

        if (e.NameScope.Find<Grid>("PART_YearView") is { } yearView)
        {
            yearView.ColumnDefinitions = new ColumnDefinitions("*,*,*,*");
            yearView.RowDefinitions = new RowDefinitions("*,*,*");
        }
    }
}
