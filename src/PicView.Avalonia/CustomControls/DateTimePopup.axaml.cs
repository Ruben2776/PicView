using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using PicView.Avalonia.Animations;

namespace PicView.Avalonia.CustomControls;

/// <summary>
/// A calendar and an analog clock side by side, sharing one cancel and accept bar,
/// so a date and a time of day are picked and committed together.
/// </summary>
public partial class DateTimePopup : UserControl
{
    private DateTime? _initialDate;
    private DateTime _initialTime;

    public DateTimePopup()
    {
        InitializeComponent();

        PartCalendar.TemplateApplied += OnCalendarTemplateApplied;

        AcceptButton.Click += async (_, _) => await Accept().ConfigureAwait(true);
        CancelButton.Click += async (_, _) => await Cancel().ConfigureAwait(true);
    }

    /// <summary>
    /// Raised when accept is clicked, before the popup fades out.
    /// </summary>
    public event EventHandler? Accepted;

    /// <summary>
    /// Raised once the popup has faded out after accept or cancel.
    /// </summary>
    public event EventHandler? Closed;

    /// <summary>
    /// Shows <paramref name="value"/> in the calendar and the clock, and remembers it so cancelling can restore it.
    /// </summary>
    public void Prime(DateTime? value)
    {
        IsVisible = true;
        Opacity = 1;

        _initialDate = value?.Date;
        _initialTime = value ?? DateTime.Now;
        Restore();
    }

    private void Restore()
    {
        PartCalendar.SelectedDate = _initialDate;
        PartCalendar.DisplayDate = _initialDate ?? DateTime.Today;
        Clock.SelectedTime = _initialTime;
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

    private async Task Accept()
    {
        Accepted?.Invoke(this, EventArgs.Empty);
        await FadeOut().ConfigureAwait(true);
    }

    private async Task Cancel()
    {
        Restore();
        await FadeOut().ConfigureAwait(true);
    }

    private async Task FadeOut()
    {
        var closeAnimation = AnimationsHelper.OpacityAnimation(1, 0, .3);
        await closeAnimation.RunAsync(this).ConfigureAwait(true);
        IsVisible = false;
        Closed?.Invoke(this, EventArgs.Empty);
    }
}
