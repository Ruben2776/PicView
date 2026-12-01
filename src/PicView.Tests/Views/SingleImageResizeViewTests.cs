using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using PicView.Avalonia.Views.Main;
using Presenter = PicView.Avalonia.Services.ToolWindows;

namespace PicView.Tests.Views;

/// <summary>
/// The Single Image Resize view sits in two columns when they fit the width it has, else in a single column. With no
/// width to go by, it is a single column only when docked at the left or right.
/// </summary>
[Collection("Sequential")]
public class SingleImageResizeViewTests
{
    public SingleImageResizeViewTests()
    {
        SetDefaults();
    }

    [AvaloniaTheory]
    [InlineData(220, true)]
    [InlineData(SingleImageResizeView.TwoColumnWidth - 1, true)]
    [InlineData(SingleImageResizeView.TwoColumnWidth, false)]
    [InlineData(600, false)]
    [InlineData(1600, false)]
    public void Width_PicksTheLayout_AndEveryControlFits(double width, bool compact)
    {
        var (view, window) = Show(width, 900, Presenter.DockedBottomPseudoClass);

        Assert.Equal(compact, view.Classes.Contains(SingleImageResizeView.CompactPseudoClass));
        var widthAt = At(view, "PixelWidthTextBox");
        var heightAt = At(view, "PixelHeightTextBox");
        var qualityAt = At(view, "QualitySlider");
        var conversionAt = At(view, "ConversionComboBox");
        var cancelAt = At(view, "CancelButton");
        var saveAt = At(view, "SaveButton");
        if (compact)
        {
            Assert.Equal(widthAt.X, heightAt.X, 3);
            Assert.True(heightAt.Y > widthAt.Y);
            Assert.True(conversionAt.Y > qualityAt.Y);
            Assert.True(saveAt.Y > cancelAt.Y);
        }
        else
        {
            Assert.Equal(widthAt.Y, heightAt.Y, 3);
            Assert.True(heightAt.X > widthAt.X);
            // Quality and Convert to sit under Width and Height
            Assert.Equal(At(view, "WidthPanel").X, At(view, "QualityPanel").X, 3);
            Assert.Equal(heightAt.X, conversionAt.X, 3);
            // The columns share the width evenly
            Assert.Equal(view.FindControl<Control>("WidthPanel")!.Bounds.Width,
                view.FindControl<Control>("HeightPanel")!.Bounds.Width, 3);
            Assert.Equal(cancelAt.Y, saveAt.Y, 3);
            Assert.True(saveAt.X > cancelAt.X);
        }

        foreach (var name in (string[])["PixelWidthTextBox", "PixelHeightTextBox", "ConversionComboBox", "SaveButton"])
        {
            var control = view.FindControl<Control>(name)!;
            var left = At(view, name).X;
            Assert.True(left >= 0, $"{name} starts outside the view");
            Assert.True(left + control.Bounds.Width <= width + 0.5, $"{name} ends outside the view");
            Assert.True(control.Bounds.Width <= SingleImageResizeView.MaximumContentWidth);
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
    public void NoWidthToGoBy_IsCompactOnlyWhenDockedAtASide(string pseudoClass, bool compact)
    {
        var view = new SingleImageResizeView();
        ((IPseudoClasses)view.Classes).Set(pseudoClass, true);

        view.Measure(Size.Infinity);

        Assert.Equal(compact, view.Classes.Contains(SingleImageResizeView.CompactPseudoClass));
        Assert.True(view.DesiredSize.Width >= (compact ? 0 : SingleImageResizeView.TwoColumnWidth));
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
        var (view, window) = Show(900, 1400, pseudoClass);

        var footer = view.FindControl<Panel>("BottomBorder")!;
        var form = view.FindControl<ScrollViewer>("FormScrollViewer")!;
        var footerTop = footer.TranslatePoint(default, view)!.Value.Y;
        var footerBottom = footerTop + footer.Bounds.Height;
        var formBottom = form.TranslatePoint(default, view)!.Value.Y + view.FindControl<Border>("MainBorder")!.DesiredSize.Height;
        if (atBottom)
        {
            Assert.Equal(view.Bounds.Height, footerBottom, 3);
            Assert.True(footerTop > formBottom);
        }
        else
        {
            Assert.Equal(formBottom, footerTop, 3);
            Assert.True(footerBottom < view.Bounds.Height);
        }

        window.Close();
    }

    [AvaloniaFact]
    public void ShortHeightAtASide_ScrollsTheFormAndKeepsTheButtonsInView()
    {
        var (view, window) = Show(260, 250, Presenter.DockedRightPseudoClass);

        var form = view.FindControl<ScrollViewer>("FormScrollViewer")!;
        var footer = view.FindControl<Panel>("BottomBorder")!;
        Assert.True(form.Extent.Height > form.Viewport.Height);
        Assert.Equal(view.Bounds.Height, footer.TranslatePoint(default, view)!.Value.Y + footer.Bounds.Height, 3);

        window.Close();
    }

    private static (SingleImageResizeView View, Window Window) Show(double width, double height, string pseudoClass)
    {
        var view = new SingleImageResizeView();
        ((IPseudoClasses)view.Classes).Set(pseudoClass, true);
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        return (view, window);
    }

    private static Point At(Control view, string name) =>
        view.FindControl<Control>(name)!.TranslatePoint(default, view)!.Value;
}
