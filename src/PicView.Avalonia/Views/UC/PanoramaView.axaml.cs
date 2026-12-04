using System.Globalization;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Media;
using PicView.Avalonia.Panorama;
using PicView.Core.DebugTools;
using PicView.Core.Models;

namespace PicView.Avalonia.Views.UC;

/// <summary>
/// The overlay that shows a panorama as a sphere the viewer stands inside of, with the bar that reports
/// where the view points and lets it be reset, widened, set to roam or closed.
/// </summary>
public partial class PanoramaView : UserControl, IDisposable
{
    private PanoramaImageSource? _source;
    private CancellationTokenSource? _loadCancellation;
    private bool _isUpdatingBar;
    private bool _isDisposed;

    /// <summary>The field of view last written into the slider, so its echo is not taken for a change by the user.</summary>
    private double _sliderFieldOfView = double.NaN;

    public PanoramaView()
    {
        InitializeComponent();
        Viewport.ViewChanged += OnViewChanged;
    }

    /// <summary>Whether the sphere is shown, which also turns the window's input into panorama input.</summary>
    public bool IsActive { get; private set; }

    /// <summary>Raised on the UI thread when the view is closed, so the image can take the input back.</summary>
    public event EventHandler? ExitRequested;

    /// <summary>
    /// Reads <paramref name="model"/>'s panorama and shows it. Returns false, leaving the flat image in
    /// place, when the model is not a panorama or its pixels cannot be read.
    /// </summary>
    public async Task<bool> ShowAsync(ImageModel? model, CancellationToken cancellationToken = default)
    {
        var info = model?.Panorama;
        var file = model?.FileInfo;
        if (info is null || file is null)
        {
            return false;
        }

        _loadCancellation?.Cancel();
        _loadCancellation?.Dispose();
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _loadCancellation = cancellation;

        PanoramaImageSource? source;
        try
        {
            // Reading a 360 photo takes long enough to be worth keeping off the UI thread
            source = await Task.Run(() => PanoramaImageSource.Load(info, file), cancellation.Token)
                .ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return false;
        }

        if (source is null || cancellation.IsCancellationRequested)
        {
            source?.Dispose();
            return false;
        }

        ReplaceSource(source);
        IsVisible = true;
        IsActive = true;
        UpdateBar();
        return true;
    }

    /// <summary>Closes the sphere and lets its pixels be collected.</summary>
    public void Hide()
    {
        if (!IsActive && !IsVisible)
        {
            return;
        }

        _loadCancellation?.Cancel();
        Viewport.ClearSource();
        ReplaceSource(null);
        IsActive = false;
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

    private void ReplaceSource(PanoramaImageSource? source)
    {
        if (ReferenceEquals(_source, source))
        {
            return;
        }

        // The sphere draws what it is given, so the control is handed the pixels before the old ones go
        if (source is null)
        {
            Viewport.ClearSource();
        }
        else
        {
            Viewport.SetSource(source);
        }

        _source?.Dispose();
        _source = source;
    }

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

    private void OnExitClick(object? sender, RoutedEventArgs e)
    {
        Hide();
        ExitRequested?.Invoke(this, EventArgs.Empty);
    }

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
        _loadCancellation?.Cancel();
        _loadCancellation?.Dispose();
        _loadCancellation = null;
        Viewport.ClearSource();
        ReplaceSource(null);
        GC.SuppressFinalize(this);
    }
}