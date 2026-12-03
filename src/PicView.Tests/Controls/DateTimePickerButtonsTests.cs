using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PicView.Avalonia.CustomControls;

namespace PicView.Tests.Controls;

[Collection("Sequential")]
public class DateTimePickerButtonsTests
{
    public DateTimePickerButtonsTests()
    {
        SetDefaults();
    }

    [AvaloniaFact]
    public void CalendarAccept_AfterClickingDay_ShouldUseClickedDate()
    {
        var (picker, popup) = ShowPickerWithPopup(new DateTime(2024, 3, 10, 14, 30, 0));

        Click(DayButton(popup, new DateTime(2024, 3, 20)));
        Click(popup.AcceptButton);

        Assert.Equal(new DateTime(2024, 3, 20, 14, 30, 0), picker.SelectedDateTime);
    }

    [AvaloniaFact]
    public void CalendarAccept_AfterClickingDayOfNextMonth_ShouldUseClickedDate()
    {
        var (picker, popup) = ShowPickerWithPopup(new DateTime(2024, 3, 10, 14, 30, 0));

        // March 2024's grid ends with the first days of April
        Click(DayButton(popup, new DateTime(2024, 4, 2)));
        Click(popup.AcceptButton);

        Assert.Equal(new DateTime(2024, 4, 2, 14, 30, 0), picker.SelectedDateTime);
    }

    [AvaloniaTheory]
    [InlineData(10, 1999, 3, 10)]
    [InlineData(10, 2024, 7, 10)]
    // February 1999 has no 31st, so the day falls back to the month's last day
    [InlineData(31, 1999, 2, 28)]
    public void CalendarAccept_AfterChangingYearOrMonthOnly_ShouldUseDisplayedYearAndMonth(int selectedDay, int year,
        int month, int expectedDay)
    {
        var (picker, popup) = ShowPickerWithPopup(new DateTime(2024, 3, selectedDay, 14, 30, 0));

        // Picking a year or month in the calendar's header moves DisplayDate without selecting a day
        popup.PartCalendar.DisplayDate = new DateTime(year, month, 1);
        Dispatcher.UIThread.RunJobs();
        Click(popup.AcceptButton);

        Assert.Equal(new DateTime(year, month, expectedDay, 14, 30, 0), picker.SelectedDateTime);
    }

    [AvaloniaFact]
    public void Accept_AfterChangingDayAndTime_ShouldSaveBoth()
    {
        var (picker, popup) = ShowPickerWithPopup(new DateTime(2024, 3, 10, 14, 30, 0));

        Click(DayButton(popup, new DateTime(2024, 3, 20)));
        // Only the clock's time of day counts, not the date it carries
        popup.Clock.SelectedTime = new DateTime(1999, 1, 1, 9, 15, 0);
        Click(popup.AcceptButton);

        Assert.Equal(new DateTime(2024, 3, 20, 9, 15, 0), picker.SelectedDateTime);
    }

    [AvaloniaFact]
    public void Accept_ShouldRunCommandOnce()
    {
        var command = new CountingCommand();
        var (picker, popup) = ShowPickerWithPopup(new DateTime(2024, 3, 10, 14, 30, 0));
        picker.Command = command;

        Click(DayButton(popup, new DateTime(2024, 3, 20)));
        popup.Clock.SelectedTime = new DateTime(2024, 3, 10, 9, 15, 0);
        Click(popup.AcceptButton);

        Assert.Equal(1, command.Count);
    }

    [AvaloniaFact]
    public void Cancel_AfterChangingDayAndTime_ShouldLeaveValueAndRestorePopup()
    {
        var original = new DateTime(2024, 3, 10, 14, 30, 0);
        var (picker, popup) = ShowPickerWithPopup(original);

        Click(DayButton(popup, new DateTime(2024, 3, 20)));
        popup.Clock.SelectedTime = new DateTime(2024, 3, 10, 9, 15, 0);
        Click(popup.CancelButton);

        Assert.Equal(original, picker.SelectedDateTime);
        Assert.Equal(original.Date, popup.PartCalendar.SelectedDate);
        Assert.Equal(original.TimeOfDay, popup.Clock.SelectedTime.TimeOfDay);
    }

    [AvaloniaFact]
    public void Accept_WhenNoValueAndNoDaySelected_ShouldUseTodaysDayInDisplayedMonth()
    {
        var (picker, popup) = ShowPickerWithPopup(null);

        popup.PartCalendar.SelectedDate = null;
        popup.PartCalendar.DisplayDate = new DateTime(2024, 5, 1);
        popup.Clock.SelectedTime = new DateTime(2024, 5, 1, 8, 0, 0);
        Dispatcher.UIThread.RunJobs();
        Click(popup.AcceptButton);

        // With nothing to keep, the day falls back to today's; May has 31 days, so it is never clamped here
        Assert.Equal(new DateTime(2024, 5, DateTime.Today.Day, 8, 0, 0), picker.SelectedDateTime);
    }

    [AvaloniaFact]
    public void Picker_ShouldHaveSingleButton()
    {
        var (picker, _) = ShowPickerWithPopup(new DateTime(2024, 3, 10, 14, 30, 0));

        Assert.Single(picker.GetVisualDescendants().OfType<IconButton>());
    }

    private static (DateTimePickerButtons Picker, DateTimePopup Popup) ShowPickerWithPopup(DateTime? selected)
    {
        var picker = new DateTimePickerButtons { Width = 300 };
        new Window { Content = picker, Width = 800, Height = 800 }.Show();
        Dispatcher.UIThread.RunJobs();
        picker.SelectedDateTime = selected;

        // The headless platform cannot open the flyout popup, so host its content in a window of its own
        // and prime it the way the picker button does before it opens the flyout
        var flyout = (Flyout)FlyoutBase.GetAttachedFlyout(picker.PickerButton)!;
        var popup = (DateTimePopup)flyout.Content!;
        flyout.Content = null;
        new Window { Content = popup, Width = 1000, Height = 800 }.Show();
        popup.Prime(picker.SelectedDateTime);
        Dispatcher.UIThread.RunJobs();

        return (picker, popup);
    }

    private static CalendarDayButton DayButton(DateTimePopup popup, DateTime date) =>
        popup.PartCalendar.GetVisualDescendants()
            .OfType<CalendarDayButton>()
            .First(b => b.DataContext is DateTime d && d == date);

    private static void Click(Visual target)
    {
        var topLevel = TopLevel.GetTopLevel(target)!;
        var center = new Point(target.Bounds.Width / 2, target.Bounds.Height / 2);
        var point = target.TranslatePoint(center, topLevel)!.Value;
        topLevel.MouseDown(point, MouseButton.Left);
        topLevel.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private sealed class CountingCommand : ICommand
    {
        public int Count { get; private set; }

#pragma warning disable CS0067
        public event EventHandler? CanExecuteChanged;
#pragma warning restore CS0067

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => Count++;
    }
}
