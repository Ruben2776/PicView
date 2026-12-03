using PicView.Core.Config;
using PicView.Core.IPlatform;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Core.Icc;

/// <summary>
/// Works out the effective <see cref="ColorTransform" /> from the color settings, the soft-proof toggle and the
/// display, publishes it to <see cref="ColorTransforms.Current" />, and reloads every tab when it changes.
/// </summary>
/// <remarks>
/// A profile file is read when its path changes, not per image, so an unchanged input keeps its profile instance and
/// the transform keeps its identity. A file that was rejected is read again on each recompute until it is accepted. Reloads are coalesced: one runs at a time, and changes during it run exactly one
/// more, which reads the latest transform. A change never waits for a reload.
/// </remarks>
public sealed class ColorManagementService : IDisposable
{
    /// <summary>The <see cref="TargetNote" /> when the system already color-manages the display.</summary>
    public const string SystemColorManaged = nameof(SystemColorManaged);

    private const string DisplayDescription = "Display";

    private readonly GlobalSettingsViewModel _settings;
    private readonly IPlatformSpecificService? _platform;
    private readonly Func<IccProfile, bool> _isSrgbEquivalent;
    // The same at-most-one-and-one-more loop the settings save uses
    private readonly CoalescedSave _reloads;
    private readonly IDisposable _subscriptions;
    private readonly Lock _gate = new();

    private readonly ReactiveProperty<ColorTransform> _current =
        new(ColorTransform.None, ReferenceEqualityComparer.Instance);

    private readonly ReactiveProperty<bool> _hasProofProfile = new(false);
    private readonly ReactiveProperty<string?> _targetNote = new(null, StringComparer.Ordinal);
    private readonly ReactiveProperty<string?> _proofNote = new(null, StringComparer.Ordinal);

    // The last read of each input; null paths and bytes mean not read yet
    private string? _customPath;
    private IccProfile? _customTarget;
    private string? _customNote;
    private string? _proofPath;
    private IccProfile? _proofProfile;
    private string? _proofRejection;
    private nint _windowHandle;
    private byte[]? _displayBytes;
    private IccProfile? _displayTarget;
    private bool _isSystemColorManaged;

    /// <param name="settings">The color settings, followed as they change.</param>
    /// <param name="platform">Reads the display's profile; null where there is none.</param>
    /// <param name="isSrgbEquivalent">Whether a target profile is effectively sRGB, so it needs no conversion.</param>
    /// <param name="reloadAll">Decodes every shown file again, after the transform changed.</param>
    public ColorManagementService(GlobalSettingsViewModel settings, IPlatformSpecificService? platform,
        Func<IccProfile, bool> isSrgbEquivalent, Func<ValueTask> reloadAll)
    {
        _settings = settings;
        _platform = platform;
        _isSrgbEquivalent = isSrgbEquivalent;
        _reloads = new CoalescedSave(async () =>
        {
            await reloadAll().ConfigureAwait(false);
            return true;
        }, nameof(ColorManagementService));

        // Nothing is shown yet, so the first transform reloads nothing
        Recompute(reload: false, readsDisplay: true);

        _subscriptions = Disposable.Combine(
            settings.ColorTargetIndex.Skip(1)
                .Subscribe(this, static (_, s) => s.Recompute(reload: true, readsDisplay: true)),
            settings.CustomProfilePath.Skip(1).Subscribe(this, static (_, s) => s.Recompute(reload: true)),
            settings.ProofProfilePath.Skip(1).Subscribe(this, static (_, s) => s.Recompute(reload: true)),
            IsSoftProofing.Skip(1).Subscribe(this, static (_, s) => s.Recompute(reload: true)));
    }

    /// <summary>
    /// Whether the shown images are soft-proofed through the proof profile. Not saved, so it starts off. Turned on
    /// without a readable proof profile, it turns itself off again.
    /// </summary>
    public BindableReactiveProperty<bool> IsSoftProofing { get; } = new(false);

    /// <summary>The effective transform, the same instance <see cref="ColorTransforms.Current" /> holds.</summary>
    public ReadOnlyReactiveProperty<ColorTransform> Current => _current;

    /// <summary>Whether a readable proof profile is set, soft-proofing on or not.</summary>
    public ReadOnlyReactiveProperty<bool> HasProofProfile => _hasProofProfile;

    /// <summary>
    /// Why the target falls back to sRGB: null when it doesn't, <see cref="SystemColorManaged" />, or the name of an
    /// <see cref="IccRejection" />. The settings show it translated.
    /// </summary>
    public ReadOnlyReactiveProperty<string?> TargetNote => _targetNote;

    /// <summary>Why the proof profile can't be used: null, or the name of an <see cref="IccRejection" />.</summary>
    public ReadOnlyReactiveProperty<string?> ProofNote => _proofNote;

    /// <summary>The reloads in flight, completed when idle. For tests.</summary>
    internal Task Reloading => _reloads.Saving;

    /// <summary>
    /// Whether the target is the display's profile, so the display a window is on matters. Otherwise a window that
    /// moves or is activated only needs <see cref="SetWindow" />.
    /// </summary>
    public bool FollowsDisplay => _settings.ColorTargetIndex.Value == (int)ColorTarget.Display;

    /// <summary>
    /// Names the window whose display a Display target reads, without reading it: the display is read once the
    /// target becomes Display, or with <see cref="UpdateDisplay" />.
    /// </summary>
    public void SetWindow(nint windowHandle)
    {
        lock (_gate)
        {
            _windowHandle = windowHandle;
        }
    }

    /// <summary>
    /// Reads the display profile and the system's color management again, for the display
    /// <paramref name="windowHandle" /> is on. Only different profile bytes, or a change in the system's color
    /// management, change the transform.
    /// </summary>
    public void UpdateDisplay(nint windowHandle)
    {
        lock (_gate)
        {
            _windowHandle = windowHandle;
        }

        Recompute(reload: true, readsDisplay: true);
    }

    private void Recompute(bool reload, bool readsDisplay = false)
    {
        lock (_gate)
        {
            var target = ResolveTarget(readsDisplay, out var targetNote);
            ReadProof(_settings.ProofProfilePath.Value ?? "");
            _targetNote.Value = targetNote;
            _proofNote.Value = _proofRejection;
            _hasProofProfile.Value = _proofProfile is not null;

            if (IsSoftProofing.Value && _proofProfile is null)
            {
                // Turning it off computes the transform again, without the proof
                IsSoftProofing.Value = false;
                return;
            }

            var proof = IsSoftProofing.Value ? _proofProfile : null;
            var current = _current.Value;
            if (ReferenceEquals(target, current.Target) && ReferenceEquals(proof, current.Proof))
            {
                return;
            }

            var next = target is null && proof is null ? ColorTransform.None : new ColorTransform(target, proof);
            ColorTransforms.Current = next;
            _current.Value = next;
        }

        if (reload)
        {
            _reloads.Soon();
        }
    }

    private IccProfile? ResolveTarget(bool readsDisplay, out string? note)
    {
        note = null;
        var index = _settings.ColorTargetIndex.Value;
        var target = Enum.IsDefined((ColorTarget)index) ? (ColorTarget)index : ColorTarget.Srgb;
        switch (target)
        {
            case ColorTarget.Display:
                if (_platform is null)
                {
                    return null;
                }

                if (readsDisplay)
                {
                    ReadDisplay(_platform);
                }

                if (_isSystemColorManaged)
                {
                    note = SystemColorManaged;
                    return null;
                }

                return _displayTarget;
            case ColorTarget.Custom:
                var path = _settings.CustomProfilePath.Value ?? "";
                // A rejected file is read again, as it may have been fixed or put in place since
                if (!string.Equals(path, _customPath, StringComparison.Ordinal) || _customNote is not null)
                {
                    _customPath = path;
                    (_customTarget, _customNote) = ReadTarget(path);
                }

                note = _customNote;
                return _customTarget;
            default:
                return null;
        }
    }

    private void ReadDisplay(IPlatformSpecificService platform)
    {
        _isSystemColorManaged = platform.IsSystemColorManaged(_windowHandle);
        var bytes = platform.GetDisplayColorProfile(_windowHandle);
        var isSame = bytes is null
            ? _displayBytes is null
            : _displayBytes is not null && bytes.AsSpan().SequenceEqual(_displayBytes);
        if (isSame)
        {
            return;
        }

        _displayBytes = bytes;
        // A display profile that can't be used is the same as none: sRGB, with nothing to tell the user
        _displayTarget = bytes is null ? null : ToTarget(IccProfileReader.Read(bytes, DisplayDescription)).Target;
    }

    private (IccProfile? Target, string? Note) ReadTarget(string path) =>
        // No file chosen is not an error
        path.Length == 0 ? (null, null) : ToTarget(IccProfileReader.Read(path));

    private (IccProfile? Target, string? Note) ToTarget(IccReadResult read)
    {
        if (read.Profile is not { } profile)
        {
            return (null, NoteOf(read.Rejection));
        }

        if (profile.ColorSpace is not IccDataColorSpace.Rgb)
        {
            return (null, nameof(IccRejection.NotIcc));
        }

        return (_isSrgbEquivalent(profile) ? null : profile, null);
    }

    private void ReadProof(string path)
    {
        // A rejected file is read again, as it may have been fixed or put in place since
        if (string.Equals(path, _proofPath, StringComparison.Ordinal) && _proofRejection is null)
        {
            return;
        }

        _proofPath = path;
        _proofProfile = null;
        _proofRejection = null;
        if (path.Length == 0)
        {
            return;
        }

        var read = IccProfileReader.Read(path);
        if (read.Profile is not { } profile)
        {
            _proofRejection = NoteOf(read.Rejection);
        }
        else if (profile.ColorSpace is IccDataColorSpace.Rgb or IccDataColorSpace.Cmyk)
        {
            _proofProfile = profile;
        }
        else
        {
            _proofRejection = nameof(IccRejection.NotIcc);
        }
    }

    private static string NoteOf(IccRejection rejection) => rejection switch
    {
        IccRejection.Missing => nameof(IccRejection.Missing),
        IccRejection.Truncated => nameof(IccRejection.Truncated),
        _ => nameof(IccRejection.NotIcc)
    };

    public void Dispose()
    {
        _subscriptions.Dispose();
        IsSoftProofing.Dispose();
        _current.Dispose();
        _hasProofProfile.Dispose();
        _targetNote.Dispose();
        _proofNote.Dispose();
    }
}
