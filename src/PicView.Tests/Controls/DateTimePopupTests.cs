using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PicView.Avalonia.CustomControls;
using DateTimePopup = PicView.Avalonia.Views.UC.Interactable.DateTimePopup;

namespace PicView.Tests.Controls;

[Collection("Sequential")]
public class DateTimePopupTests
{
    private static readonly DateTime Value = new(2024, 3, 10, 14, 30, 0);

    public DateTimePopupTests()
    {
        SetDefaults();
    }

    [AvaloniaFact]
    public void Constructor_ShowsTheValue()
    {
        var (_, popup) = Show(new DateTimePopup(Value));

        Assert.Equal(Value.Date, popup.PartCalendar.SelectedDate);
        Assert.Equal(new DateTime(2024, 3, 1), new DateTime(popup.PartCalendar.DisplayDate.Year,
            popup.PartCalendar.DisplayDate.Month, 1));
        Assert.Equal(Value.TimeOfDay, popup.Clock.SelectedTime.TimeOfDay);
    }

    [AvaloniaFact]
    public void Constructor_DateBefore1601_DoesNotThrow()
    {
        var exception = Record.Exception(() => Show(new DateTimePopup(new DateTime(1500, 1, 1, 8, 0, 0))));

        Assert.Null(exception);
    }

    [AvaloniaFact]
    public void Popup_InSizeToContentHost_ShouldLayOutClockFace()
    {
        var (_, popup) = Show(new DateTimePopup(Value));

        Assert.True(popup.Clock.DigitalTime.Bounds.Width > 0);
    }

    [AvaloniaFact]
    public void Clock_ShowsTheRemainingTimeArcs()
    {
        // In the morning, when the remaining hours are drawn in the border color instead of the accent color
        var (_, popup) = Show(new DateTimePopup(Value.Date.AddHours(9)));

        var arcs = popup.Clock.GetVisualDescendants().OfType<Arc>()
            .Where(x => x.Name is "remainingHoursArc" or "remainingMinutesArc").ToList();
        Assert.Equal(2, arcs.Count);
        Assert.All(arcs, x => Assert.NotEqual(0, Assert.IsType<SolidColorBrush>(x.Stroke).Color.A));
    }

    [AvaloniaFact]
    public void Popup_ShouldStretchCalendarToClockHeight()
    {
        var (_, popup) = Show(new DateTimePopup(Value));

        var calendarItem = popup.PartCalendar.GetVisualDescendants().OfType<CalendarItem>().Single();
        Assert.Equal(popup.Clock.Bounds.Height, calendarItem.Bounds.Height, 0.5);
        Assert.Equal(popup.PartCalendar.Bounds.Width, calendarItem.Bounds.Width, 0.5);
    }

    [AvaloniaFact]
    public void Popup_ShouldSpreadDaysOverStretchedCalendar()
    {
        var (_, popup) = Show(new DateTimePopup(Value));

        var calendarItem = popup.PartCalendar.GetVisualDescendants().OfType<CalendarItem>().Single();
        var days = calendarItem.GetVisualDescendants().OfType<CalendarDayButton>().ToList();
        var right = days.Max(d => d.TranslatePoint(new Point(d.Bounds.Width, 0), calendarItem)!.Value.X);
        var bottom = days.Max(d => d.TranslatePoint(new Point(0, d.Bounds.Height), calendarItem)!.Value.Y);

        // The month grid keeps its margin of 10, inside the calendar's 1px border
        Assert.Equal(popup.PartCalendar.Bounds.Width - 10, right, 2.0);
        Assert.Equal(popup.Clock.Bounds.Height - 10, bottom, 2.0);
    }

    [AvaloniaFact]
    public void Popup_InNarrowHost_ScalesContentToFit()
    {
        var (window, popup) = Show(new DateTimePopup(Value), width: 400);

        var acceptRight = popup.AcceptButton
            .TranslatePoint(new Point(popup.AcceptButton.Bounds.Width, 0), window)!.Value.X;
        Assert.True(acceptRight <= window.Bounds.Width, $"✓ ends at {acceptRight}, past the window's 400");
        Assert.True(popup.Fit.Bounds.Width < popup.PartCalendar.Bounds.Width + popup.Clock.Bounds.Width);
    }

    [AvaloniaFact]
    public void Accept_Twice_RaisesAcceptedOnce()
    {
        var (_, popup) = Show(new DateTimePopup(Value));
        var accepted = 0;
        popup.Accepted += (_, _) => accepted++;

        Click(popup.AcceptButton);
        Click(popup.AcceptButton);

        Assert.Equal(1, accepted);
    }

    [AvaloniaFact]
    public void Cancel_RaisesNoAccepted()
    {
        var (_, popup) = Show(new DateTimePopup(Value));
        var accepted = 0;
        popup.Accepted += (_, _) => accepted++;

        popup.Cancel();
        Click(popup.AcceptButton);

        Assert.Equal(0, accepted);
    }

    [AvaloniaFact]
    public void Escape_RaisesNoAccepted()
    {
        var (window, popup) = Show(new DateTimePopup(Value));
        var accepted = 0;
        popup.Accepted += (_, _) => accepted++;

        Press(window, popup, Key.Escape, PhysicalKey.Escape);
        Click(popup.AcceptButton);

        Assert.Equal(0, accepted);
    }

    [AvaloniaFact]
    public void Enter_RaisesAccepted()
    {
        var (window, popup) = Show(new DateTimePopup(Value));
        var accepted = 0;
        popup.Accepted += (_, _) => accepted++;

        Press(window, popup, Key.Enter, PhysicalKey.Enter);

        Assert.Equal(1, accepted);
    }

    [AvaloniaTheory]
    [InlineData(Key.Down, PhysicalKey.ArrowDown)]
    [InlineData(Key.PageDown, PhysicalKey.PageDown)]
    [InlineData(Key.Home, PhysicalKey.Home)]
    [InlineData(Key.End, PhysicalKey.End)]
    public void ScrollKeys_DoNotReachTheHost(Key key, PhysicalKey physicalKey)
    {
        var (window, popup) = Show(new DateTimePopup(Value));
        var host = (Panel)popup.Parent!;
        var reached = false;
        host.AddHandler(InputElement.KeyDownEvent, (_, _) => reached = true, RoutingStrategies.Bubble);

        Press(window, popup, key, physicalKey);

        Assert.False(reached);
    }

    private static (Window Window, DateTimePopup Popup) Show(DateTimePopup popup, double width = 1000)
    {
        var window = new Window { Content = new Panel { Children = { popup } }, Width = width, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        PopUpTestHelper.WaitForOpening(popup);
        return (window, popup);
    }

    private static void Press(Window window, DateTimePopup popup, Key key, PhysicalKey physicalKey)
    {
        popup.Focus();
        window.KeyPress(key, RawInputModifiers.None, physicalKey, null);
        window.KeyRelease(key, RawInputModifiers.None, physicalKey, null);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Click(Visual target)
    {
        // A pop-up whose closing animation finished has left the window: nothing to click
        if (TopLevel.GetTopLevel(target) is not { } topLevel)
        {
            return;
        }

        var center = new Point(target.Bounds.Width / 2, target.Bounds.Height / 2);
        var point = target.TranslatePoint(center, topLevel)!.Value;
        topLevel.MouseDown(point, MouseButton.Left);
        topLevel.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }
}
