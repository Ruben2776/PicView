using Avalonia;
using Avalonia.Controls;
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

        PickersRow.SizeChanged += (_, _) => FitBarAndArrow();
        AcceptButton.Click += async (_, _) => await Accept().ConfigureAwait(true);
        CancelButton.Click += async (_, _) => await Cancel().ConfigureAwait(true);
    }

    public event EventHandler? Accepted;
    public event EventHandler? Cancelled;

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

    private void FitBarAndArrow()
    {
        var width = PickersRow.Bounds.Width;
        CancelButton.Width = AcceptButton.Width = width / 2;

        // The flyout opens centred above the button, so the arrow's tip goes in the middle
        DownArrow.Margin = new Thickness(width / 2 - 15, -4, 0, 0);
    }

    private async Task Accept()
    {
        Accepted?.Invoke(this, EventArgs.Empty);
        var closeAnimation = AnimationsHelper.OpacityAnimation(1, 0, .3);
        await closeAnimation.RunAsync(this).ConfigureAwait(true);
        IsVisible = false;
    }

    private async Task Cancel()
    {
        Restore();
        var closeAnimation = AnimationsHelper.OpacityAnimation(1, 0, .3);
        await closeAnimation.RunAsync(this).ConfigureAwait(true);
        IsVisible = false;
        Cancelled?.Invoke(this, EventArgs.Empty);
    }
}
