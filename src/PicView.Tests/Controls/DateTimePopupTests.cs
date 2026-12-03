using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PicView.Avalonia.CustomControls;

namespace PicView.Tests.Controls;

[Collection("Sequential")]
public class DateTimePopupTests
{
    public DateTimePopupTests()
    {
        SetDefaults();
    }

    [AvaloniaFact]
    public void Popup_InSizeToContentHost_ShouldSettleToCalendarPlusClockWidth()
    {
        var popup = ShowInSizeToContentWindow();

        // A flyout sizes itself to its content, so a bar that sizes itself from the row it sits under
        // would widen the popup every layout pass until Avalonia gives up on layout
        var expected = popup.PartCalendar.Bounds.Width + popup.Clock.Bounds.Width;
        Assert.Equal(expected, popup.Bounds.Width, 0.5);
    }

    [AvaloniaFact]
    public void Popup_InSizeToContentHost_ShouldLayOutClockFace()
    {
        var popup = ShowInSizeToContentWindow();

        Assert.True(popup.Clock.DigitalTime.Bounds.Width > 0);
    }

    [AvaloniaFact]
    public void Popup_ShouldStretchCalendarToClockHeight()
    {
        var popup = ShowInSizeToContentWindow();

        var calendarItem = popup.PartCalendar.GetVisualDescendants().OfType<CalendarItem>().Single();
        Assert.Equal(popup.Clock.Bounds.Height, calendarItem.Bounds.Height, 0.5);
        Assert.Equal(popup.PartCalendar.Bounds.Width, calendarItem.Bounds.Width, 0.5);
    }

    [AvaloniaFact]
    public void Popup_ShouldSpreadDaysOverStretchedCalendar()
    {
        var popup = ShowInSizeToContentWindow();

        var calendarItem = popup.PartCalendar.GetVisualDescendants().OfType<CalendarItem>().Single();
        var days = calendarItem.GetVisualDescendants().OfType<CalendarDayButton>().ToList();
        var right = days.Max(d => d.TranslatePoint(new Point(d.Bounds.Width, 0), calendarItem)!.Value.X);
        var bottom = days.Max(d => d.TranslatePoint(new Point(0, d.Bounds.Height), calendarItem)!.Value.Y);

        // The month grid keeps its margin of 10, inside the calendar's 1px border
        Assert.Equal(popup.PartCalendar.Bounds.Width - 10, right, 2.0);
        Assert.Equal(popup.Clock.Bounds.Height - 10, bottom, 2.0);
    }

    private static DateTimePopup ShowInSizeToContentWindow()
    {
        var popup = new DateTimePopup();
        popup.Prime(new DateTime(2024, 3, 10, 14, 30, 0));
        new Window { Content = popup, SizeToContent = SizeToContent.WidthAndHeight }.Show();
        Dispatcher.UIThread.RunJobs();
        return popup;
    }
}
