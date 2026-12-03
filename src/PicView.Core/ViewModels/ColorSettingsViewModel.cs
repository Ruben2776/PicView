using PicView.Core.Config;
using PicView.Core.Icc;
using R3;

namespace PicView.Core.ViewModels;

/// <summary>
/// What the color management rows of the Settings window show besides the settings themselves: whether the custom
/// profile row applies, and the translated notes on why a target or proof profile can't be used.
/// </summary>
public sealed class ColorSettingsViewModel
{
    private const int CustomTargetIndex = (int)ColorTarget.Custom;

    private readonly ColorManagementService _service;
    private readonly TranslationViewModel _translation;

    public ColorSettingsViewModel(ColorManagementService service, GlobalSettingsViewModel settings,
        TranslationViewModel translation)
    {
        _service = service;
        _translation = translation;
        IsCustomTarget = new BindableReactiveProperty<bool>(settings.ColorTargetIndex.Value == CustomTargetIndex);
        settings.ColorTargetIndex.Subscribe(this, static (index, self) =>
            self.IsCustomTarget.Value = index == CustomTargetIndex);

        Refresh();
        service.TargetNote.Subscribe(this, static (_, self) => self.Refresh());
        service.ProofNote.Subscribe(this, static (_, self) => self.Refresh());
        translation.LanguageChanged.Subscribe(this, static (_, self) => self.Refresh());
    }

    /// <summary>Whether the custom profile row applies, which is when the target is a custom profile.</summary>
    public BindableReactiveProperty<bool> IsCustomTarget { get; }

    /// <summary>Why the target falls back to sRGB, in the current language; null when it doesn't.</summary>
    public BindableReactiveProperty<string?> TargetNoteText { get; } = new();

    /// <summary>Why the proof profile can't be used, in the current language; null when it can.</summary>
    public BindableReactiveProperty<string?> ProofNoteText { get; } = new();

    private void Refresh()
    {
        TargetNoteText.Value = Translate(_service.TargetNote.CurrentValue);
        ProofNoteText.Value = Translate(_service.ProofNote.CurrentValue);
    }

    private string? Translate(string? note) => note switch
    {
        ColorManagementService.SystemColorManaged => _translation.ColorSystemManagedNote.Value,
        nameof(IccRejection.Missing) => _translation.ColorProfileMissing.Value,
        null => null,
        _ => _translation.ColorProfileInvalid.Value
    };
}
