using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Interfaces;
using PicView.Core.Sizing;
using PicView.Tests.WindowBehavior;

namespace PicView.Tests.Controls;

[Collection("Sequential")]
public class DateTimeInputTests
{
    [AvaloniaFact]
    public void ValidationTextBox_SetEmpty_ShouldToggleEmptyPseudoClass()
    {
        var box = new ValidationTextBox();
        // Newly created TextBox with empty text has :empty
        Assert.Contains(ValidationTextBox.Empty, box.Classes);

        box.SetEmpty(false);
        Assert.DoesNotContain(ValidationTextBox.Empty, box.Classes);

        box.SetEmpty(true);
        Assert.Contains(ValidationTextBox.Empty, box.Classes);
    }

    [AvaloniaFact]
    public void ValidationTextBox_SetError_ShouldToggleErrorPseudoClass()
    {
        var box = new ValidationTextBox();
        Assert.DoesNotContain(ValidationTextBox.Error, box.Classes);

        box.SetError(true);
        Assert.Contains(ValidationTextBox.Error, box.Classes);

        box.SetError(false);
        Assert.DoesNotContain(ValidationTextBox.Error, box.Classes);
    }

    [AvaloniaFact]
    public void DateTimeInput_BuiltDisabledInAMainWindow_ShowsSeparatorsOnceEnabled()
    {
        SetDefaults();
        // Image Info's Date taken is in a panel that is disabled until the image's EXIF has loaded
        var input = new DateTimeInput { SelectedDateTime = new DateTime(2026, 12, 4, 17, 38, 0) };
        var panel = new StackPanel { IsEnabled = false, Children = { input } };
        var window = new TestMainWindow(new NoOpModeAdapter()) { Content = panel, Width = 600, Height = 200 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        panel.IsEnabled = true;
        for (var i = 0; i < 5; i++)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }

        var separators = input.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.Text is { } text && text.Trim().Length == 1).ToList();
        Assert.NotEmpty(separators);
        Assert.All(separators, s => Assert.True(s.IsVisible, $"'{s.Text}' stays hidden"));
        window.Close();
    }

    private sealed class NoOpModeAdapter : IWindowModeAdapter
    {
        public bool SkipsInitialNativeState => false;

        public void EnterNativeState(MainWindow window, WindowModeState state)
        {
        }
    }

    [AvaloniaFact]
    public void DateTimeInput_InitialState_ShouldHaveEmptyPseudoClass()
    {
        var input = new DateTimeInput();
        Assert.Contains(DateTimeInput.Empty, input.Classes);
        Assert.DoesNotContain(DateTimeInput.Error, input.Classes);
    }

    [AvaloniaFact]
    public void DateTimeInput_WhenBoxesEmpty_ShouldHaveEmptyAndNotError()
    {
        var input = new DateTimeInput();
        var window = new Window { Content = input };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.NotNull(input.YearBox);
        Assert.NotNull(input.MonthBox);
        Assert.NotNull(input.DayBox);
        Assert.NotNull(input.HourBox);
        Assert.NotNull(input.MinuteBox);

        Assert.Contains(DateTimeInput.Empty, input.Classes);
        Assert.DoesNotContain(DateTimeInput.Error, input.Classes);

        Assert.Contains(ValidationTextBox.Empty, input.YearBox!.Classes);
        Assert.DoesNotContain(ValidationTextBox.Error, input.YearBox.Classes);

        Assert.Contains(ValidationTextBox.Empty, input.MonthBox!.Classes);
        Assert.DoesNotContain(ValidationTextBox.Error, input.MonthBox.Classes);
    }

    // An empty input reads as blank, and hints at the current date it falls back to only while being typed in
    [AvaloniaFact]
    public void DateTimeInput_WhenEmpty_ShowsTheCurrentDateAsPlaceholderOnlyWhileFocused()
    {
        var input = new DateTimeInput();
        var other = new TextBox();
        var window = new Window { Content = new StackPanel { Children = { input, other } } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        ValidationTextBox[] boxes = [input.YearBox!, input.MonthBox!, input.DayBox!, input.HourBox!, input.MinuteBox!];

        Assert.All(boxes, b => Assert.Null(b.PlaceholderText));

        input.YearBox!.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(DateTime.Now.Year.ToString("D4", CultureInfo.CurrentCulture), input.YearBox.PlaceholderText);
        Assert.All(boxes, b => Assert.False(string.IsNullOrEmpty(b.PlaceholderText)));

        other.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.All(boxes, b => Assert.Null(b.PlaceholderText));
        window.Close();
    }

    [AvaloniaFact]
    public void DateTimeInput_WhenValidDateTimeSet_ShouldClearEmptyAndError()
    {
        var input = new DateTimeInput();
        var window = new Window { Content = input };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        input.SelectedDateTime = new DateTime(2026, 9, 7, 14, 30, 0);
        Dispatcher.UIThread.RunJobs();

        Assert.DoesNotContain(DateTimeInput.Empty, input.Classes);
        Assert.DoesNotContain(DateTimeInput.Error, input.Classes);

        Assert.DoesNotContain(ValidationTextBox.Empty, input.YearBox!.Classes);
        Assert.DoesNotContain(ValidationTextBox.Error, input.YearBox.Classes);
        Assert.Equal("2026", input.YearBox.Text);

        Assert.DoesNotContain(ValidationTextBox.Empty, input.MonthBox!.Classes);
        Assert.DoesNotContain(ValidationTextBox.Error, input.MonthBox.Classes);
        Assert.Equal("09", input.MonthBox.Text);
    }

    [AvaloniaFact]
    public void DateTimeInput_WhenCleared_ShouldSetEmptyAndNotError()
    {
        var input = new DateTimeInput();
        var window = new Window { Content = input };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        input.SelectedDateTime = new DateTime(2026, 9, 7, 14, 30, 0);
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain(DateTimeInput.Empty, input.Classes);

        input.SelectedDateTime = null;
        Dispatcher.UIThread.RunJobs();

        Assert.Contains(DateTimeInput.Empty, input.Classes);
        Assert.DoesNotContain(DateTimeInput.Error, input.Classes);
        Assert.Contains(ValidationTextBox.Empty, input.YearBox!.Classes);
        Assert.DoesNotContain(ValidationTextBox.Error, input.YearBox.Classes);
        Assert.Empty(input.YearBox.Text ?? string.Empty);
    }

    [AvaloniaFact]
    public void DateTimeInput_WhenInvalidMonthEntered_ShouldSetErrorAndNotOverallEmpty()
    {
        var input = new DateTimeInput();
        var window = new Window { Content = input };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        // Start with a valid date
        input.SelectedDateTime = new DateTime(2026, 9, 7, 14, 30, 0);
        Dispatcher.UIThread.RunJobs();

        // User enters an invalid month
        input.MonthBox!.Text = "99";
        Dispatcher.UIThread.RunJobs();

        Assert.Contains(ValidationTextBox.Error, input.MonthBox.Classes);
        Assert.DoesNotContain(ValidationTextBox.Empty, input.MonthBox.Classes);

        Assert.Contains(DateTimeInput.Error, input.Classes);
        Assert.DoesNotContain(DateTimeInput.Empty, input.Classes);
        Assert.Null(input.SelectedDateTime);
    }

    [AvaloniaFact]
    public void DateTimeInput_WhenNonNumericEntered_ShouldSetError()
    {
        var input = new DateTimeInput();
        var window = new Window { Content = input };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        input.SelectedDateTime = new DateTime(2026, 9, 7, 14, 30, 0);
        Dispatcher.UIThread.RunJobs();

        input.YearBox!.Text = "abcd";
        Dispatcher.UIThread.RunJobs();

        Assert.Contains(ValidationTextBox.Error, input.YearBox.Classes);
        Assert.DoesNotContain(ValidationTextBox.Empty, input.YearBox.Classes);

        Assert.Contains(DateTimeInput.Error, input.Classes);
        Assert.DoesNotContain(DateTimeInput.Empty, input.Classes);
        Assert.Null(input.SelectedDateTime);
    }

    [AvaloniaFact]
    public void DateTimeInput_WhenInvalidDateCombinationEntered_ShouldSetError()
    {
        var input = new DateTimeInput();
        var window = new Window { Content = input };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        // 2026-02-28 is valid
        input.SelectedDateTime = new DateTime(2026, 2, 28, 12, 0, 0);
        Dispatcher.UIThread.RunJobs();

        // Enter Feb 30 (invalid combination)
        input.DayBox!.Text = "30";
        Dispatcher.UIThread.RunJobs();

        Assert.Contains(ValidationTextBox.Error, input.DayBox.Classes);
        Assert.Contains(DateTimeInput.Error, input.Classes);
        Assert.Null(input.SelectedDateTime);
    }

    [AvaloniaFact]
    public void DateTimeInput_WhenValueErased_ShouldBeEmptyInsteadOfError()
    {
        var input = new DateTimeInput();
        var window = new Window { Content = input };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        // Start with a valid date
        input.SelectedDateTime = new DateTime(2026, 9, 7, 14, 30, 0);
        Dispatcher.UIThread.RunJobs();

        // User erases the month
        input.MonthBox!.Text = string.Empty;
        Dispatcher.UIThread.RunJobs();

        Assert.Contains(ValidationTextBox.Empty, input.MonthBox.Classes);
        Assert.DoesNotContain(ValidationTextBox.Error, input.MonthBox.Classes);

        Assert.DoesNotContain(DateTimeInput.Error, input.Classes);
        Assert.Contains(DateTimeInput.Empty, input.Classes);
        Assert.Null(input.SelectedDateTime);
    }

    [AvaloniaFact]
    public void DateTimeInput_GetEnteredDateTime_ShouldReturnValidDateTime()
    {
        var input = new DateTimeInput();
        var window = new Window { Content = input };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        input.SelectedDateTime = new DateTime(2026, 9, 7, 14, 30, 0);
        Dispatcher.UIThread.RunJobs();

        var entered = input.GetEnteredDateTime();
        Assert.NotNull(entered);
        Assert.Equal(2026, entered.Value.Year);
        Assert.Equal(9, entered.Value.Month);
        Assert.Equal(7, entered.Value.Day);

        // Invalid input returns null without throwing
        input.MonthBox!.Text = "99";
        Assert.Null(input.GetEnteredDateTime());

        input.MonthBox.Text = "invalid";
        Assert.Null(input.GetEnteredDateTime());
    }
}
