using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.Main;
using PicView.Core.Models;
using PicView.Core.Saving;
using PicView.Core.Sizing;
using PicView.Core.ToolWindows;
using PicView.Core.ViewModels;
using Presenter = PicView.Avalonia.Services.ToolWindows;

namespace PicView.Tests.Views;

/// <summary>
/// The Single Image Resize view sits in two columns when they fit the width it has, else in a single column. What fits
/// is measured from its content, so a label that is shown or translated moves the point where it changes. With no
/// width to go by, it is two columns.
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
    [InlineData(300, true)]
    [InlineData(600, false)]
    [InlineData(1600, false)]
    public void Width_PicksTheLayout_AndEveryControlFits(double width, bool compact)
    {
        var (view, window) = Show(width, 900, Presenter.DockedLeftPseudoClass);

        Assert.Equal(compact, view.IsCompact);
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
    [InlineData(220)]
    [InlineData(300)]
    public void Compact_PutsTheLinkAtTheRightOfWidthAndHeight_MidwayBetweenThem(double width)
    {
        var (view, window) = Show(width, 900, Presenter.DockedLeftPseudoClass);
        // In pixels, as the view model would show it
        view.FindControl<Control>("PercentWidthTextBox")!.IsVisible = false;
        view.FindControl<Control>("PercentHeightTextBox")!.IsVisible = false;
        window.UpdateLayout();
        Assert.True(view.IsCompact);

        var widthBox = view.FindControl<Control>("PixelWidthTextBox")!;
        var link = view.FindControl<Control>("LinkChainButton")!;
        var linkAt = At(view, "LinkChainButton");
        var widthMiddle = At(view, "PixelWidthTextBox").Y + widthBox.Bounds.Height / 2;
        var heightMiddle = At(view, "PixelHeightTextBox").Y + widthBox.Bounds.Height / 2;

        // Beside the boxes, not between them
        Assert.True(linkAt.X >= At(view, "PixelWidthTextBox").X + widthBox.Bounds.Width);
        Assert.True(linkAt.X + link.Bounds.Width <= width + 0.5);
        Assert.Equal((widthMiddle + heightMiddle) / 2, linkAt.Y + link.Bounds.Height / 2, 0);
        // Height follows Width with no row left for the link
        Assert.True(At(view, "HeightPanel").Y - (At(view, "WidthPanel").Y + view.FindControl<Control>("WidthPanel")!.Bounds.Height) <= 14.5);
        Assert.True(view.FindControl<LinkBracket>("LinkBracket")!.IsEffectivelyVisible);

        window.Close();
    }

    [AvaloniaFact]
    public void TwoColumns_HidesTheBracket()
    {
        var (view, window) = Show(900, 900, Presenter.DockedLeftPseudoClass);

        Assert.False(view.IsCompact);
        Assert.False(view.FindControl<LinkBracket>("LinkBracket")!.IsEffectivelyVisible);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(Presenter.WindowedPseudoClass)]
    [InlineData(Presenter.FloatingPseudoClass)]
    [InlineData(Presenter.DockedLeftPseudoClass)]
    [InlineData(Presenter.DockedRightPseudoClass)]
    public void NoWidthToGoBy_IsTwoColumnsInEveryState(string pseudoClass)
    {
        var view = new SingleImageResizeView();
        ((IPseudoClasses)view.Classes).Set(pseudoClass, true);

        view.Measure(Size.Infinity);

        Assert.False(view.IsCompact);
        Assert.True(view.DesiredSize.Width >= view.PreferredWidth);
    }

    [AvaloniaTheory]
    [InlineData("Remove image metadata")]
    // The longest translation shipped (French)
    [InlineData("Supprimer les métadonnées de l'image")]
    // Longer than a column can grow under the content's MaxWidth, as a future translation may be
    [InlineData("Supprimer toutes les métadonnées de l'image enregistrée")]
    public void Options_NeverCutTheirLabelInTwoColumns(string label)
    {
        // The label of Remove image metadata is wider than a field, so the options need more width than the form
        for (var width = 260; width <= 900; width += 20)
        {
            var (view, window) = Show(width, 900, Presenter.DockedLeftPseudoClass, label);
            var toggle = MetadataToggle(view);

            if (!view.IsCompact)
            {
                Assert.True(LabelFits(toggle), $"The label is cut in two columns at {width}");
            }

            window.Close();
        }
    }

    [AvaloniaFact]
    public void DockedAtASideOfTheSmallestMainWindow_KeepsEveryControlInside()
    {
        var (dock, content, view, window) = DockAtLeft(SizeDefaults.WindowMinSize, SizeDefaults.WindowMinSize,
            "Remove image metadata");

        Assert.True(content.Bounds.Width >= 99);
        Assert.True(view.IsCompact);
        foreach (var name in (string[])["PixelWidthTextBox", "PixelHeightTextBox", "QualitySlider",
                     "ConversionComboBox", "RemoveMetadataButton", "CompressionComboBox", "CancelButton", "SaveButton"])
        {
            var control = view.FindControl<Control>(name)!;
            var left = At(view, name).X;
            Assert.True(left >= 0 && left + control.Bounds.Width <= view.Bounds.Width + 0.5, $"{name} leaves the view");
        }

        window.Close();
        GC.KeepAlive(dock);
    }

    [AvaloniaFact]
    public void DockedAtASide_NarrowsWithTheMainWindow_AndChangesItsLayout()
    {
        var (dock, _, view, window) = DockAtLeft(1600, 900);
        Assert.False(view.IsCompact);
        var wide = dock.ExtentAt(ToolWindowEdge.Left);

        window.Width = 700;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        Assert.True(dock.ExtentAt(ToolWindowEdge.Left) < wide);
        Assert.True(view.IsCompact);

        window.Width = 1600;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        Assert.Equal(wide, dock.ExtentAt(ToolWindowEdge.Left), 3);
        Assert.False(view.IsCompact);
        window.Close();
    }

    [AvaloniaFact]
    public void DockedAtASide_NarrowEnoughToStack_FitsTheOptionsLabel()
    {
        // Narrow enough that the options' long label needs the single column
        var (_, _, view, window) = DockAtLeft(700, 900, "Supprimer les métadonnées de l'image");

        Assert.True(LabelFits(MetadataToggle(view)), "The label is cut");
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("Remove image metadata")]
    [InlineData("Supprimer les métadonnées de l'image")]
    public void DockedAtASide_KeepsTheFormInTwoColumns_ThoughTheOptionsStack(string label)
    {
        // The form fits two columns in the share of the width a side gives, though the options' label does not
        var (_, _, view, window) = DockAtLeft(1148, 1079, label);
        var toggle = MetadataToggle(view);

        Assert.False(view.IsCompact);
        Assert.True(LabelFits(toggle), "The label is cut");
        // The options take one column each where they do not fit beside each other
        var compression = view.FindControl<Control>("CompressionPanel")!;
        Assert.True(At(view, "CompressionPanel").Y >= At(view, "RemoveMetadataButton").Y + toggle.Bounds.Height);
        Assert.True(At(view, "CompressionPanel").X + compression.Bounds.Width <= view.Bounds.Width + 0.5);
        AssertButtonsInView(view);
        window.Close();
    }

    [AvaloniaFact]
    public void TurningCompactAtTheSameWidth_StacksTheButtons()
    {
        // A label longer than the width even with the options stacked, as a change of language may bring, turns the
        // view compact at the width it had wide, where the footer keeps what it measured unless it is measured again
        var (view, window) = Show(420, 900, Presenter.DockedLeftPseudoClass);
        Assert.False(view.IsCompact);

        MetadataToggle(view).Text = "Supprimer toutes les métadonnées de l'image enregistrée sur le disque";
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        Assert.True(view.IsCompact);
        Assert.True(At(view, "SaveButton").Y >= At(view, "CancelButton").Y + 35);
        AssertButtonsInView(view);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(Presenter.WindowedPseudoClass)]
    [InlineData(Presenter.FloatingPseudoClass)]
    [InlineData(Presenter.DockedLeftPseudoClass)]
    [InlineData(Presenter.DockedRightPseudoClass)]
    public void State_KeepsTheButtonsAtTheBottom(string pseudoClass)
    {
        var (view, window) = Show(900, 1400, pseudoClass);

        var footer = view.FindControl<Panel>("BottomBorder")!;
        var form = view.FindControl<ScrollViewer>("FormScrollViewer")!;
        var footerTop = footer.TranslatePoint(default, view)!.Value.Y;
        var formBottom = form.TranslatePoint(default, view)!.Value.Y + view.FindControl<Border>("MainBorder")!.DesiredSize.Height;
        Assert.Equal(view.Bounds.Height, footerTop + footer.Bounds.Height, 3);
        Assert.True(footerTop >= formBottom);

        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(ToolWindowEdge.Left)]
    [InlineData(ToolWindowEdge.Right)]
    public void DockedInTheSmallestMainWindow_FitsAndKeepsTheButtonsInView(ToolWindowEdge edge)
    {
        var content = new Border();
        var dock = new ToolWindowDock { ShowsHandles = false };
        dock.Children.Add(content);
        var window = new Window { Content = dock, Width = SizeDefaults.WindowMinSize, Height = SizeDefaults.WindowMinSize };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var view = new SingleImageResizeView();
        ((IPseudoClasses)view.Classes).Set(
            edge is ToolWindowEdge.Left ? Presenter.DockedLeftPseudoClass : Presenter.DockedRightPseudoClass, true);

        dock.Dock(view, edge, null, canResize: false);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        // The image keeps room, and the view's controls stay inside it
        Assert.True(content.Bounds.Width >= 99 && content.Bounds.Height >= 99);
        foreach (var name in (string[])["PixelWidthTextBox", "ConversionComboBox", "CancelButton", "SaveButton"])
        {
            var control = view.FindControl<Control>(name)!;
            var left = At(view, name).X;
            Assert.True(left >= 0 && left + control.Bounds.Width <= view.Bounds.Width + 0.5, $"{name} leaves the view");
        }

        var footer = view.FindControl<Panel>("BottomBorder")!;
        Assert.Equal(view.Bounds.Height, footer.TranslatePoint(default, view)!.Value.Y + footer.Bounds.Height, 3);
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

    [AvaloniaFact]
    public void SvgOutput_DisablesSaveAndTheOptionsForPixels()
    {
        var (view, window) = Show(600, 900, Presenter.WindowedPseudoClass);
        var mainVm = new MainWindowViewModel(null!, null!, null!, null!);
        mainVm.WindowTabs.ActiveTab.Value.Display(new ImageModel
        {
            Image = new Border(), PixelWidth = 4, PixelHeight = 2
        });
        using var resize = new ResizeImageViewModel(mainVm.WindowTabs.ActiveTabShown, mainVm.EffectsRenderChanged,
            new ShownFileWriter(static () => null), static (_, _) => Task.FromResult<string?>(null), static _ => { }, static () => { });
        mainVm.ResizeImageViewModel = resize;
        view.DataContext = mainVm;
        Dispatcher.UIThread.RunJobs();
        var save = view.FindControl<Control>("SaveButton")!;
        Control[] options = [MetadataToggle(view), view.FindControl<Control>("CompressionComboBox")!];

        Assert.True(save.IsEffectivelyEnabled);
        Assert.All(options, static option => Assert.True(option.IsEffectivelyEnabled));

        resize.CanSave.Value = false;
        resize.AreEncodeOptionsEnabled.Value = false;
        Dispatcher.UIThread.RunJobs();

        Assert.False(save.IsEffectivelyEnabled);
        Assert.All(options, static option => Assert.False(option.IsEffectivelyEnabled));

        window.Close();
    }

    private static (SingleImageResizeView View, Window Window) Show(double width, double height, string pseudoClass,
        string? metadataLabel = null)
    {
        var view = Create(pseudoClass, metadataLabel);
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        return (view, window);
    }

    // A view with no view model, with the metadata label it would show in a language
    private static SingleImageResizeView Create(string pseudoClass, string? metadataLabel)
    {
        var view = new SingleImageResizeView();
        ((IPseudoClasses)view.Classes).Set(pseudoClass, true);
        if (metadataLabel is not null)
        {
            MetadataToggle(view).Text = metadataLabel;
        }

        return view;
    }

    private static TextToggleButton MetadataToggle(SingleImageResizeView view) =>
        view.FindControl<TextToggleButton>("RemoveMetadataButton")!;

    private static bool LabelFits(TextToggleButton toggle)
    {
        var label = toggle.GetVisualDescendants().OfType<TextBlock>().First();
        var labelEnd = label.TranslatePoint(new Point(label.Bounds.Width, 0), toggle)!.Value.X;
        return labelEnd <= toggle.Bounds.Width + 0.5;
    }

    // The view docked at the left of a Main Window's dock, as the tool window docks it
    private static (ToolWindowDock Dock, Border Content, SingleImageResizeView View, Window Window) DockAtLeft(
        double width, double height, string? metadataLabel = null)
    {
        var content = new Border();
        var dock = new ToolWindowDock { ShowsHandles = false };
        dock.Children.Add(content);
        var window = new Window { Content = dock, Width = width, Height = height };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var view = Create(Presenter.DockedLeftPseudoClass, metadataLabel);
        dock.Dock(view, ToolWindowEdge.Left, null, canResize: false);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        return (dock, content, view, window);
    }

    // The buttons lie whole inside the footer, which ends at the view's bottom
    private static void AssertButtonsInView(SingleImageResizeView view)
    {
        var footer = view.FindControl<Panel>("BottomBorder")!;
        var footerBottom = footer.TranslatePoint(default, view)!.Value.Y + footer.Bounds.Height;
        Assert.Equal(view.Bounds.Height, footerBottom, 3);
        foreach (var name in (string[])["CancelButton", "SaveButton"])
        {
            var bottom = At(view, name).Y + view.FindControl<Control>(name)!.Bounds.Height;
            Assert.True(bottom <= footerBottom + 0.5, $"{name} is cut at the bottom");
        }
    }

    private static Point At(Control view, string name) =>
        view.FindControl<Control>(name)!.TranslatePoint(default, view)!.Value;
}
