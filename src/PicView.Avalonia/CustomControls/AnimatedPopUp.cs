using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using PicView.Avalonia.Animations;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.CustomControls;

[TemplatePart("PART_Overlay", typeof(Panel))]
[TemplatePart("PART_Border", typeof(Border))]
public class AnimatedPopUp : ContentControl
{
    public static readonly AvaloniaProperty<bool> ClickingOutsideClosesProperty =
        AvaloniaProperty.Register<AnimatedPopUp, bool>(nameof(ClickingOutsideCloses));

    private Border? _partBorder;
    private Panel? _partOverlay;

    private const double AnimSpeed = 0.3;
    
    protected AnimatedPopUp()
    {
        Loaded += async delegate { await AnimatedOpening().ConfigureAwait(false); };
    }

    public bool ClickingOutsideCloses
    {
        get => (bool)GetValue(ClickingOutsideClosesProperty)!;
        set => SetValue(ClickingOutsideClosesProperty, value);
    }

    /// <summary>
    /// Raised on the UI thread once <see cref="AnimatedOpening"/> has finished showing the pop-up.
    /// </summary>
    public event EventHandler? Opened;

    protected override Type StyleKeyOverride => typeof(AnimatedPopUp);

    /// <summary>
    /// Runs the pop-up's default action, which <see cref="Input.ContextualActionHandler.Confirm"/> means in a dialog.
    /// </summary>
    /// <returns><c>false</c> when the pop-up has no default action.</returns>
    public virtual ValueTask<bool> ConfirmAsync() => ValueTask.FromResult(false);

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _partOverlay = e.NameScope.Find<Panel>("PART_Overlay");
        _partBorder = e.NameScope.Find<Border>("PART_Border");

        _partOverlay?.Opacity = 0;
        _partBorder?.Opacity = 0;

        if (_partOverlay != null)
        {
            _partOverlay.PointerPressed += async (_, _) => await OnOverlayPointerPressed().ConfigureAwait(false);
        }
    }

    private async Task OnOverlayPointerPressed()
    {
        if (!ClickingOutsideCloses)
        {
            return;
        }

        if (_partBorder is { IsPointerOver: false })
        {
            await AnimatedClosing().ConfigureAwait(false);
        }
    }

    public async Task AnimatedOpening()
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
        {
            return;
        }

        // A dialog in the Main Window replaces its drop-down menu
        if (topLevel is MainWindow { DataContext: MainWindowViewModel vm })
        {
            vm.TopTitlebarViewModel.CloseDropDownMenu();
        }

        IsHitTestVisible = true;
        IsVisible = true;

        if (Settings.Animation!.DisableMenuAnimation)
        {
            _partOverlay?.Opacity = 1;
            _partBorder?.Opacity = 1;
            Opened?.Invoke(this, EventArgs.Empty);
            return;
        }

        const int fromX = 50;
        const int fromY = 100;
        const int toX = 0;
        const int toY = 0;
        var fadeIn = AnimationsHelper.OpacityAnimation(0, 1, AnimSpeed);
        var centering = AnimationsHelper.CenteringAnimation(fromX, fromY, toX, toY, AnimSpeed);
        await Task.WhenAll(
            fadeIn.RunAsync(_partOverlay),
            fadeIn.RunAsync(_partBorder),
            centering.RunAsync(_partBorder)
        ).ConfigureAwait(true);

        Opened?.Invoke(this, EventArgs.Empty);
    }

    public async Task AnimatedClosing(bool remove = true)
    {
        // One that was never shown has nothing to animate, and one with menu animations off closes at once
        if (TopLevel.GetTopLevel(this) is null || _partOverlay is null || _partBorder is null ||
            Settings.Animation!.DisableMenuAnimation)
        {
            FinishClosing(remove);
            return;
        }

        const int fromX = 0;
        const int fromY = 0;
        const int toX = 50;
        const int toY = 100;
        var fadeOut = AnimationsHelper.OpacityAnimation(1, 0, AnimSpeed);
        var centering = AnimationsHelper.CenteringAnimation(fromX, fromY, toX, toY, AnimSpeed);
        await Task.WhenAll(
            fadeOut.RunAsync(_partOverlay),
            fadeOut.RunAsync(_partBorder),
            centering.RunAsync(_partBorder)
        ).ConfigureAwait(true);
        FinishClosing(remove);
    }

    /// <summary>
    /// Takes the pop-up out of the panel that holds it, wherever that is, or only hides it when
    /// <paramref name="remove"/> is <c>false</c>.
    /// </summary>
    internal void FinishClosing(bool remove)
    {
        if (remove)
        {
            (Parent as Panel)?.Children.Remove(this);
        }
        else
        {
            IsHitTestVisible = false;
            IsVisible = false;
        }
    }
}
