using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace PicView.Avalonia.CustomControls.Acrylic;

public class AcrylicBackdrop : Control
{
    /// <summary>
    /// <see cref="ExperimentalAcrylicMaterial"/> used as default for the <see cref="Material"/> property.
    /// </summary>
    public static readonly ExperimentalAcrylicMaterial DefaultMaterial =
        new()
        {
            MaterialOpacity = 0.1,
            TintColor = Colors.White,
            TintOpacity = 0.1,
            PlatformTransparencyCompensationLevel = 0
        };

    /// <summary>
    /// <see cref="ExperimentalAcrylicMaterial"/> property linked with <see cref="Material"/>.
    /// </summary>
    public static readonly StyledProperty<ExperimentalAcrylicMaterial> MaterialProperty =
        AvaloniaProperty.Register<AcrylicBackdrop, ExperimentalAcrylicMaterial>
            (nameof(Material), defaultValue: DefaultMaterial);

    /// <summary>
    /// <see cref="Avalonia.CornerRadius"/> property linked with <see cref="CornerRadius"/>.
    /// </summary>
    public static readonly StyledProperty<CornerRadius> CornerRadiusProperty =
        AvaloniaProperty.Register<AcrylicBackdrop, CornerRadius>
            (nameof(CornerRadius));


    /// <summary>
    /// <see cref="bool"/> property linked with <see cref="CacheRenderResult"/>
    /// </summary>
    public static readonly StyledProperty<bool> CacheRenderResultProperty =
        AvaloniaProperty.Register<AcrylicBackdrop, bool>
            (nameof(CacheRenderResult), defaultValue: false);

    /// <summary>
    /// <see cref="ExperimentalAcrylicMaterial"/> used for the acrylic effect.
    /// </summary>
    public ExperimentalAcrylicMaterial Material
    {
        get => GetValue(MaterialProperty);
        set => SetValue(MaterialProperty, value);
    }

    /// <summary>
    /// <see cref="CornerRadius"/> used for the acrylic effect.
    /// </summary>
    public CornerRadius CornerRadius
    {
        get => GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    /// <summary>
    /// Cache the shader to be used for rendering. This is not only a performance enhancement.
    /// It can also help to create an effect similar to <see cref="ForcePermanentRender"/> as long as
    /// the background is not animated. You should enable <see cref="ListenToPropertyChanges"/>
    /// since without it, the cache will almost never update.
    /// </summary>
    public bool CacheRenderResult
    {
        get => GetValue(CacheRenderResultProperty);
        set => SetValue(CacheRenderResultProperty, value);
    }

    static AcrylicBackdrop()
    {
        AffectsRender<AcrylicBackdrop>(
            MaterialProperty, 
            CornerRadiusProperty,
            CacheRenderResultProperty);
    }

    private TopLevel? _topLevel;
    private bool _enableConstantRendering;

    /// <inheritdoc/>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);

        OnListenToPropertyChangesChanged(true);
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _topLevel = null;
        
        OnForcePermanentRenderChanged(false);
        OnListenToPropertyChangesChanged(false);
    }

    private void OnForcePermanentRenderChanged(bool value)
    {
        if (value)
        {
            _enableConstantRendering = true;
            _topLevel?.RequestAnimationFrame(OnAnimationFrame);
            return;
        }
        _enableConstantRendering = false;
    }

    private void OnListenToPropertyChangesChanged(bool value)
    {
        if (value)
        {
            AcrylicUtils.AttachListenerToParents(this, OnWatchedPropertyChanged);
            AcrylicUtils.AttachListenerToChildren(this, OnWatchedPropertyChanged);
            return;
        }
        AcrylicUtils.DetachListenerFromParents(this, OnWatchedPropertyChanged);
        AcrylicUtils.DetachListenerFromChildren(this, OnWatchedPropertyChanged);
    }

    private void OnWatchedPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        InvalidateVisual();
    }

    private void OnAnimationFrame(TimeSpan timestamp)
    {
        if (!_enableConstantRendering || _topLevel is null)
            return;

        InvalidateVisual();

        _topLevel.RequestAnimationFrame(OnAnimationFrame);
    }

    /// <summary>
    /// Renders the acrylic effect using the <see cref="Material"/> and <see cref="CornerRadius"/> properties.
    /// </summary>
    /// <param name="context">The drawing context.</param>
    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var material = (ImmutableExperimentalAcrylicMaterial)Material.ToImmutable();

        context.Custom(
            new AcrylicBlurRenderOperation(material, 
                new Rect(Bounds.Size), CornerRadius,
                CacheRenderResult));
    }
}