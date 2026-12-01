using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Threading;
using PicView.Avalonia.Views.Main;
using PicView.Tests.Config;
using Presenter = PicView.Avalonia.Services.ToolWindows;

namespace PicView.Tests.Views;

/// <summary>
/// The Single Image Resize view keeps its side by side layout, but stacks its controls when docked at the left or right.
/// </summary>
[Collection("Sequential")]
public class SingleImageResizeViewTests
{
    public SingleImageResizeViewTests()
    {
        SetDefaults();
    }

    [AvaloniaTheory]
    [InlineData(Presenter.WindowedPseudoClass, false)]
    [InlineData(Presenter.FloatingPseudoClass, false)]
    [InlineData(Presenter.DockedTopPseudoClass, false)]
    [InlineData(Presenter.DockedBottomPseudoClass, false)]
    [InlineData(Presenter.DockedLeftPseudoClass, true)]
    [InlineData(Presenter.DockedRightPseudoClass, true)]
    public void State_StacksTheControlsOnlyWhenDockedAtASide(string pseudoClass, bool stacked)
    {
        var view = new SingleImageResizeView();
        var window = new Window { Width = 900, Height = 600, Content = view };
        window.Show();
        ((IPseudoClasses)view.Classes).Set(pseudoClass, true);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var expected = stacked ? Orientation.Vertical : Orientation.Horizontal;
        Assert.Equal(expected, view.FindControl<StackPanel>("SizeRow")!.Orientation);
        Assert.Equal(expected, ((StackPanel)view.FindControl<StackPanel>("ConversionPanel")!.Parent!).Orientation);
        Assert.Equal(expected, view.FindControl<StackPanel>("BottomBorder")!.Orientation);
        Assert.Equal(stacked ? double.NaN : 80, view.FindControl<StackPanel>("BottomBorder")!.Height);

        var width = view.FindControl<TextBox>("PixelWidthTextBox")!;
        var height = view.FindControl<TextBox>("PixelHeightTextBox")!;
        var widthAt = width.TranslatePoint(default, view)!.Value;
        var heightAt = height.TranslatePoint(default, view)!.Value;
        if (stacked)
        {
            Assert.Equal(widthAt.X, heightAt.X);
            Assert.True(heightAt.Y > widthAt.Y);
        }
        else
        {
            Assert.Equal(widthAt.Y, heightAt.Y);
            Assert.True(heightAt.X > widthAt.X);
        }

        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(Presenter.WindowedPseudoClass, false)]
    [InlineData(Presenter.FloatingPseudoClass, false)]
    [InlineData(Presenter.DockedTopPseudoClass, false)]
    [InlineData(Presenter.DockedBottomPseudoClass, false)]
    [InlineData(Presenter.DockedLeftPseudoClass, true)]
    [InlineData(Presenter.DockedRightPseudoClass, true)]
    public void State_FixesTheFooterAtTheBottomOnlyWhenDockedAtASide(string pseudoClass, bool atBottom)
    {
        var view = new SingleImageResizeView();
        var window = new Window { Width = 900, Height = 1400, Content = view };
        window.Show();
        ((IPseudoClasses)view.Classes).Set(pseudoClass, true);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var footer = view.FindControl<StackPanel>("BottomBorder")!;
        var main = view.FindControl<Border>("MainBorder")!;
        var footerTop = footer.TranslatePoint(default, view)!.Value.Y;
        var footerBottom = footerTop + footer.Bounds.Height;
        var mainBottom = main.TranslatePoint(default, view)!.Value.Y + main.Bounds.Height;
        if (atBottom)
        {
            Assert.Equal(view.Bounds.Height, footerBottom, 3);
            Assert.True(footerTop > mainBottom);
        }
        else
        {
            Assert.Equal(mainBottom, footerTop, 3);
            Assert.True(footerBottom < view.Bounds.Height);
        }

        window.Close();
    }
}
