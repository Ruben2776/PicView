using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PicView.Avalonia.Controllers;
using PicView.Avalonia.CustomControls;
using R3;
using DateTimePickerButtons = PicView.Avalonia.Views.UC.Interactable.DateTimePickerButtons;
using DateTimePopup = PicView.Avalonia.Views.UC.Interactable.DateTimePopup;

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
        var (picker, popup, _) = ShowPickerWithPopup(new DateTime(2024, 3, 10, 14, 30, 0));

        Click(DayButton(popup, new DateTime(2024, 3, 20)));
        Click(popup.AcceptButton);

        Assert.Equal(new DateTime(2024, 3, 20, 14, 30, 0), picker.SelectedDateTime);
    }

    [AvaloniaFact]
    public void CalendarAccept_AfterClickingDayOfNextMonth_ShouldUseClickedDate()
    {
        var (picker, popup, _) = ShowPickerWithPopup(new DateTime(2024, 3, 10, 14, 30, 0));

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
        var (picker, popup, _) = ShowPickerWithPopup(new DateTime(2024, 3, selectedDay, 14, 30, 0));

        // Picking a year or month in the calendar's header moves DisplayDate without selecting a day
        popup.PartCalendar.DisplayDate = new DateTime(year, month, 1);
        Dispatcher.UIThread.RunJobs();
        Click(popup.AcceptButton);

        Assert.Equal(new DateTime(year, month, expectedDay, 14, 30, 0), picker.SelectedDateTime);
    }

    [AvaloniaFact]
    public void Accept_AfterChangingDayAndTime_ShouldSaveBoth()
    {
        var (picker, popup, _) = ShowPickerWithPopup(new DateTime(2024, 3, 10, 14, 30, 0));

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
        var (picker, popup, _) = ShowPickerWithPopup(new DateTime(2024, 3, 10, 14, 30, 0));
        picker.Command = command;

        Click(DayButton(popup, new DateTime(2024, 3, 20)));
        popup.Clock.SelectedTime = new DateTime(2024, 3, 10, 9, 15, 0);
        Click(popup.AcceptButton);

        Assert.Equal(1, command.Count);
    }

    [AvaloniaFact]
    public void Cancel_AfterChangingDayAndTime_ShouldLeaveValue()
    {
        var original = new DateTime(2024, 3, 10, 14, 30, 0);
        var command = new CountingCommand();
        var (picker, popup, _) = ShowPickerWithPopup(original);
        picker.Command = command;

        Click(DayButton(popup, new DateTime(2024, 3, 20)));
        popup.Clock.SelectedTime = new DateTime(2024, 3, 10, 9, 15, 0);
        Click(popup.CancelButton);

        Assert.Equal(original, picker.SelectedDateTime);
        Assert.Equal(0, command.Count);
    }

    [AvaloniaFact]
    public void Accept_WhenNoValueAndNoDaySelected_ShouldUseTodaysDayInDisplayedMonth()
    {
        var (picker, popup, _) = ShowPickerWithPopup(null);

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
        var (picker, _, _) = ShowPickerWithPopup(new DateTime(2024, 3, 10, 14, 30, 0));

        Assert.Single(picker.GetVisualDescendants().OfType<IconButton>());
    }

    [AvaloniaFact]
    public void PickerButton_AddsOnePopupToTheHost()
    {
        var (picker, popup, _) = ShowPickerWithPopup(new DateTime(2024, 3, 10, 14, 30, 0));

        var host = (Panel)picker.Parent!;
        Assert.Same(popup, Assert.Single(host.Children.OfType<DateTimePopup>()));
    }

    [AvaloniaFact]
    public void PickerButton_WhileOpen_DoesNotOpenAnother()
    {
        var (picker, popup, _) = ShowPickerWithPopup(new DateTime(2024, 3, 10, 14, 30, 0));

        picker.PickerButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        var host = (Panel)picker.Parent!;
        Assert.Single(host.Children.OfType<DateTimePopup>());
        Assert.Same(popup, picker.OpenPopup);
    }

    [AvaloniaFact]
    public void ImageChange_FromABackgroundThread_CancelsWithoutCommitting()
    {
        var original = new DateTime(2024, 3, 10, 14, 30, 0);
        var command = new CountingCommand();
        var (picker, popup, imageChanges) = ShowPickerWithPopup(original);
        picker.Command = command;

        // A tab shows an image that was not preloaded, and publishes Shown, from a pool thread
        Click(DayButton(popup, new DateTime(2024, 3, 20)));
        var poolThread = new Thread(() => imageChanges.OnNext(Unit.Default));
        poolThread.Start();
        poolThread.Join();
        Dispatcher.UIThread.RunJobs();
        Click(popup.AcceptButton);

        Assert.Equal(original, picker.SelectedDateTime);
        Assert.Equal(0, command.Count);
    }

    [AvaloniaFact]
    public void Closing_GivesFocusBackToWhatHadItBefore()
    {
        var picker = new DateTimePickerButtons { Width = 300 };
        var textBox = new TextBox();
        var host = new Panel { Children = { new StackPanel { Children = { textBox, picker } } } };
        new Window { Content = host, Width = 1000, Height = 800 }.Show();
        Dispatcher.UIThread.RunJobs();
        picker.PopUpHost = host;
        picker.ImageChanges = new Subject<Unit>();
        textBox.Focus();

        picker.PickerButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        var popup = picker.OpenPopup!;
        PopUpTestHelper.WaitForOpening(popup);
        Click(popup.CancelButton);
        // The end of the closing slide, which headless never reaches once an opening slide has run
        popup.FinishClosing(remove: true);
        Dispatcher.UIThread.RunJobs();

        // So a second Escape does what it did before the pop-up opened, in Image Info, instead of reaching the main
        // window's keybinds with nothing focused
        Assert.True(textBox.IsFocused);
        Assert.Null(picker.OpenPopup);
    }

    [AvaloniaFact]
    public void RightClickInThePopup_DoesNotReachImageInfosContextMenu()
    {
        var (picker, popup, _) = ShowPickerWithPopup(new DateTime(2024, 3, 10, 14, 30, 0));
        var host = (Panel)picker.Parent!;
        var reached = false;
        host.AddHandler(Control.ContextRequestedEvent, (_, _) => reached = true, RoutingStrategies.Bubble);

        // Releasing the right button raises ContextRequested from what is under the pointer; Image Info's own
        // ContextMenu opens on it when it bubbles up unhandled
        popup.AcceptButton.RaiseEvent(new ContextRequestedEventArgs());

        Assert.False(reached);
    }

    [AvaloniaFact]
    public void ImageChange_WhileOpen_CancelsWithoutCommitting()
    {
        var original = new DateTime(2024, 3, 10, 14, 30, 0);
        var command = new CountingCommand();
        var (picker, popup, imageChanges) = ShowPickerWithPopup(original);
        picker.Command = command;

        Click(DayButton(popup, new DateTime(2024, 3, 20)));
        imageChanges.OnNext(Unit.Default);
        Click(popup.AcceptButton);

        Assert.Equal(original, picker.SelectedDateTime);
        Assert.Equal(0, command.Count);
    }

    [AvaloniaFact]
    public void PickerButton_WithNoHost_DoesNothing()
    {
        var picker = new DateTimePickerButtons { Width = 300 };
        new Window { Content = picker, Width = 800, Height = 800 }.Show();
        Dispatcher.UIThread.RunJobs();

        picker.PickerButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.Null(picker.OpenPopup);
    }

    [AvaloniaFact]
    public void RightClickOnThePopup_IsNotImageInfos()
    {
        var (picker, popup, _) = ShowPickerWithPopup(new DateTime(2024, 3, 10, 14, 30, 0));

        // A right-click on the dimmed overlay or in the pop-up must not open Image Info's context menu
        Assert.True(ImageInfoViewController.IsFromPopUp(popup));
        Assert.True(ImageInfoViewController.IsFromPopUp(popup.AcceptButton));
        Assert.False(ImageInfoViewController.IsFromPopUp(picker.PickerButton));
        Assert.False(ImageInfoViewController.IsFromPopUp(null));
    }

    private static (DateTimePickerButtons Picker, DateTimePopup Popup, Subject<Unit> ImageChanges)
        ShowPickerWithPopup(DateTime? selected)
    {
        var picker = new DateTimePickerButtons { Width = 300 };
        var host = new Panel { Children = { picker } };
        new Window { Content = host, Width = 1000, Height = 800 }.Show();
        Dispatcher.UIThread.RunJobs();
        picker.SelectedDateTime = selected;

        var imageChanges = new Subject<Unit>();
        picker.PopUpHost = host;
        picker.ImageChanges = imageChanges;
        picker.PickerButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        PopUpTestHelper.WaitForOpening(picker.OpenPopup!);

        return (picker, picker.OpenPopup!, imageChanges);
    }

    private static CalendarDayButton DayButton(DateTimePopup popup, DateTime date) =>
        popup.PartCalendar.GetVisualDescendants()
            .OfType<CalendarDayButton>()
            .First(b => b.DataContext is DateTime d && d == date);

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
