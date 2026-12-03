using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using PicView.Avalonia.Views.Config;
using PicView.Core.Config;
using PicView.Core.Icc;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.SettingsSearch;
using PicView.Core.ViewModels;
using PicView.Tests.Config;

namespace PicView.Tests.Views;

/// <summary>The Color management rows of the Image page of the Settings window.</summary>
[Collection("Sequential")]
public class ImageSettingsViewTests : IDisposable
{
    public ImageSettingsViewTests()
    {
        SetDefaults();
    }

    public void Dispose()
    {
        ColorTransforms.Current = ColorTransform.None;
    }

    private static (CoreViewModel Core, ImageSettingsView View, Window Window) Create()
    {
        var core = new CoreViewModel(null, _ => new ImageModel(), StartedSettings.New());
        core.Translation.ColorProfileMissing.Value = "missing";
        core.Translation.ColorProfileInvalid.Value = "invalid";
        core.Translation.ColorSystemManagedNote.Value = "managed";
        var view = new ImageSettingsView { DataContext = core };
        var window = new Window { Width = 900, Height = 900, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (core, view, window);
    }

    [AvaloniaFact]
    public void ColorManagementGroup_HasItsHeadingAboveTheColorTarget()
    {
        var (core, view, window) = Create();
        core.Translation.ColorManagement.Value = "Color management";
        Dispatcher.UIThread.RunJobs();
        var heading = view.FindControl<TextBlock>("ColorManagementHeading")!;
        var target = view.FindControl<Control>("ColorTargetBox")!;

        Assert.Equal("Color management", heading.Text);
        Assert.True(heading.Classes.Contains("searchHeader"));
        Assert.True(heading.TranslatePoint(default(Point), view)!.Value.Y < target.TranslatePoint(default(Point), view)!.Value.Y);
        window.Close();
    }

    [AvaloniaFact]
    public void CustomProfileRow_ShowsOnlyForCustomTarget()
    {
        var (core, view, window) = Create();
        var row = view.FindControl<Control>("CustomProfileRow")!;
        var display = view.FindControl<ComboBoxItem>("DisplayProfileItem")!;

        Assert.False(row.IsVisible);
        Assert.Equal(OperatingSystem.IsWindows(), display.IsVisible);

        core.GlobalSettings.ColorTargetIndex.Value = (int)ColorTarget.Custom;
        Dispatcher.UIThread.RunJobs();
        Assert.True(row.IsVisible);

        core.GlobalSettings.ColorTargetIndex.Value = (int)ColorTarget.Srgb;
        Dispatcher.UIThread.RunJobs();
        Assert.False(row.IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public void TargetBox_FollowsTheSettingAndWritesIt()
    {
        var (core, view, window) = Create();
        var box = view.FindControl<ComboBox>("ColorTargetBox")!;

        core.GlobalSettings.ColorTargetIndex.Value = (int)ColorTarget.Custom;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((int)ColorTarget.Custom, box.SelectedIndex);

        box.SelectedIndex = (int)ColorTarget.Srgb;
        Assert.Equal((int)ColorTarget.Srgb, core.GlobalSettings.ColorTargetIndex.Value);
        window.Close();
    }

    [AvaloniaFact]
    public void SearchingProfile_FindsTheColorRows()
    {
        Assert.True(TranslationManager.LoadLanguage("en"));

        var found = SettingsSearchIndex.Search(SettingsSearchIndex.Build(), "profile");
        var keys = found.Select(item => item.Key).ToList();

        Assert.Contains(SettingKey.ColorTarget, keys);
        Assert.Contains(SettingKey.CustomColorProfile, keys);
        Assert.Contains(SettingKey.SoftProofProfile, keys);
    }

    [AvaloniaFact]
    public void MissingCustomFile_ShowsTheMissingNote_AndClearingItHidesIt()
    {
        var (core, view, window) = Create();
        var note = view.FindControl<TextBlock>("TargetNoteBlock")!;
        var proofNote = view.FindControl<TextBlock>("ProofNoteBlock")!;
        Assert.False(note.IsVisible);
        Assert.False(proofNote.IsVisible);

        core.GlobalSettings.ColorTargetIndex.Value = (int)ColorTarget.Custom;
        core.GlobalSettings.CustomProfilePath.Value = Path.Combine(Path.GetTempPath(), "no-such-profile.icc");
        Dispatcher.UIThread.RunJobs();

        Assert.True(note.IsVisible);
        Assert.Equal("missing", note.Text);

        core.GlobalSettings.ProofProfilePath.Value = Path.Combine(Path.GetTempPath(), "no-such-proof.icc");
        Dispatcher.UIThread.RunJobs();
        Assert.True(proofNote.IsVisible);
        Assert.Equal("missing", proofNote.Text);

        core.GlobalSettings.ColorTargetIndex.Value = (int)ColorTarget.Srgb;
        core.GlobalSettings.ProofProfilePath.Value = string.Empty;
        Dispatcher.UIThread.RunJobs();
        Assert.False(note.IsVisible);
        Assert.False(proofNote.IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public void Notes_FollowALanguageChange()
    {
        var (core, view, window) = Create();
        var note = view.FindControl<TextBlock>("TargetNoteBlock")!;
        core.GlobalSettings.ColorTargetIndex.Value = (int)ColorTarget.Custom;
        core.GlobalSettings.CustomProfilePath.Value = Path.Combine(Path.GetTempPath(), "no-such-profile.icc");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("missing", note.Text);

        Assert.True(TranslationManager.LoadLanguage("en"));
        core.Translation.UpdateLanguage();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("The profile file could not be found.", note.Text);
        window.Close();
    }
}
