using System.Globalization;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Media;
using PicView.Avalonia.Panorama;
using PicView.Core.DebugTools;

namespace PicView.Avalonia.Views.UC;

/// <summary>
/// The overlay that shows a panorama as a sphere the viewer stands inside of, with the bar that reports
/// where the view points and lets it be reset, widened, set to roam or closed.
/// </summary>
public partial class PanoramaView : UserControl, IDisposable
{
    private bool _isUpdatingBar;
    private bool _isDisposed;

    /// <summary>The field of view last written into the slider, so its echo is not taken for a change by the user.</summary>
    private double _sliderFieldOfView = double.NaN;

    public PanoramaView()
    {
        InitializeComponent();
        Viewport.ViewChanged += OnViewChanged;
    }

    /// <summary>Raised on the UI thread when the Exit button asks to close the view. The view stays up until its
    /// owner hides it.</summary>
    public event EventHandler? ExitRequested;

    /// <summary>Shows <paramref name="texture"/> as the sphere. The viewport takes its own reference to it.</summary>
    internal void Show(PanoramaTexture texture)
    {
        Viewport.SetTexture(texture);
        IsVisible = true;
        UpdateBar();
    }

    /// <summary>Closes the sphere and lets go of its texture.</summary>
    internal void Hide()
    {
        Viewport.ClearTexture();
        IsVisible = false;
    }

    /// <summary>Turns the view a step, as the arrow keys do.</summary>
    public void RotateStep(double yawDegrees, double pitchDegrees) =>
        Viewport.RotateStep(yawDegrees, pitchDegrees);

    /// <summary>Widens or narrows the view, as the wheel does.</summary>
    public void ZoomBy(double wheelDelta) =>
        Viewport.Zoom(Math.Pow(0.85, wheelDelta));

    /// <summary>Looks straight ahead again.</summary>
    public void ResetView() => Viewport.ResetView();

    /// <summary>Starts or stops the slow drift around the sphere.</summary>
    public void ToggleAutoRotate() => Viewport.ToggleAutoRotate();

    private void OnViewChanged(object? sender, EventArgs e) => UpdateBar();

    /// <summary>
    /// Writes where the view points into the bar, and keeps the controls in step with it as the wheel or
    /// the sphere changes them.
    /// </summary>
    private void UpdateBar()
    {
        if (_isUpdatingBar)
        {
            return;
        }

        _isUpdatingBar = true;
        try
        {
            var yaw = Viewport.YawDegrees;
            var fov = Viewport.VerticalFovDegrees;
            HeadingText.Text = string.Create(CultureInfo.CurrentCulture, $"{yaw:0}°  ·  {fov:0}°");

            if (Math.Abs(FieldOfViewSlider.Value - fov) > 0.5)
            {
                _sliderFieldOfView = fov;
                FieldOfViewSlider.Value = fov;
            }

            AutoRotateButton.FontWeight = Viewport.IsAutoRotating ? FontWeight.Bold : FontWeight.Normal;
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(PanoramaView), nameof(UpdateBar), e);
        }
        finally
        {
            _isUpdatingBar = false;
        }
    }

    private void OnResetClick(object? sender, RoutedEventArgs e) => ResetView();

    private void OnAutoRotateClick(object? sender, RoutedEventArgs e) => ToggleAutoRotate();

    private void OnExitClick(object? sender, RoutedEventArgs e) => ExitRequested?.Invoke(this, EventArgs.Empty);

    private void OnFieldOfViewChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (_isUpdatingBar)
        {
            return;
        }

        // Writing the value from the bar raises the same event once it is no longer being written
        if (Math.Abs(e.NewValue - _sliderFieldOfView) < 0.5)
        {
            return;
        }

        _sliderFieldOfView = e.NewValue;
        Viewport.SetVerticalFieldOfView(e.NewValue);
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        Viewport.ViewChanged -= OnViewChanged;
        Viewport.ClearTexture();
        GC.SuppressFinalize(this);
    }
}