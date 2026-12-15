using System.Globalization;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using PicView.Avalonia.Gallery;
using PicView.Avalonia.Views.Config;
using PicView.Core.Config;
using PicView.Core.Gallery;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Tests.Gallery;

/// <summary>
/// The Thumbnail Stretch of the Docked Gallery and the Expanded Gallery: how it loads from the settings file, how the
/// Settings window picks it, and how thumbnails follow the gallery that is shown.
/// </summary>
[Collection("Sequential")]
public class ThumbnailStretchTests
{
    public ThumbnailStretchTests()
    {
        ObservableSystem.DefaultFrameProvider = new MockFrameProvider();
        TranslationManager.Init();
        SetDefaults();
    }

    private sealed class MockFrameProvider : FrameProvider
    {
        public override long GetFrameCount() => 0;
        public override void Register(IFrameRunnerWorkItem callback) => callback.MoveNext(0);
    }

    // Settings files up to 5.1.4 are version 2.0. Those from 5.0.6 and earlier can hold 2 (Fill) and 3 (None), which
    // 5.1.0 removed, and from 5.1.0 the Settings window saved 2 and 3 when Square or Fill Square was picked
    [Theory]
    [InlineData("DockedGalleryStretchMode", 2)]
    [InlineData("DockedGalleryStretchMode", 3)]
    [InlineData("ExpandedGalleryStretchMode", 2)]
    [InlineData("ExpandedGalleryStretchMode", 3)]
    public void SavedThumbnailStretch_RemovedValue_LoadsAsAnExistingStretch(string key, int saved)
    {
        var loaded = LoadGallerySetting(2.0, key, saved);

        Assert.True(Enum.IsDefined(GetStretch(loaded, key)));
    }

    [AvaloniaTheory]
    [InlineData("DockedGallerySquareItem", GalleryStretchMode.Square)]
    [InlineData("DockedGalleryFillSquareItem", GalleryStretchMode.FillSquare)]
    public void DockedComboBox_PickingAnItem_SetsThatThumbnailStretch(string itemName, GalleryStretchMode expected)
    {
        var (gallerySettings, view) = ShowGallerySettings();
        var stored = (Settings.Gallery.DockedGalleryStretchMode, Settings.Gallery.ExpandedGalleryStretchMode);

        view.FindControl<ComboBox>("DockedGalleryComboBox")!.SelectedItem = view.FindControl<ComboBoxItem>(itemName);

        // The Active Main Window's, which it stores only when it closes
        Assert.Equal(stored, (Settings.Gallery.DockedGalleryStretchMode, Settings.Gallery.ExpandedGalleryStretchMode));
        Assert.Equal(expected, gallerySettings.DockedGalleryStretchMode.Value);
        Assert.Equal(expected == GalleryStretchMode.Square, gallerySettings.IsDockedStretchSquare.Value);
        Assert.Equal(expected == GalleryStretchMode.FillSquare, gallerySettings.IsDockedStretchSquareFill.Value);
    }

    [AvaloniaTheory]
    [InlineData("DockedGallerySquareItem", GalleryStretchMode.Square)]
    [InlineData("DockedGalleryFillSquareItem", GalleryStretchMode.FillSquare)]
    [InlineData("DockedGalleryUniformItem", GalleryStretchMode.Uniform)]
    public void DockedComboBox_GalleryMenuSetsStretch_ShowsIt(string itemName, GalleryStretchMode mode)
    {
        var (gallerySettings, view) = ShowGallerySettings();
        var comboBox = view.FindControl<ComboBox>("DockedGalleryComboBox")!;

        // Pick something else in the combo box first, so it has to follow the menu rather than keep its selection
        comboBox.SelectedIndex = mode is GalleryStretchMode.Uniform ? 1 : 0;
        gallerySettings.SetDockedStretchModeCommand.Execute(mode);

        Assert.Same(view.FindControl<ComboBoxItem>(itemName), comboBox.SelectedItem);
    }

    [AvaloniaTheory]
    [InlineData(GalleryStretchMode.Square)]
    [InlineData(GalleryStretchMode.FillSquare)]
    public void GridStretchButton_GalleryMenuSetsStretch_MarksItCurrent(GalleryStretchMode mode)
    {
        var (gallerySettings, view) = ShowGallerySettings();
        gallerySettings.SetExpandedDisplayModeCommand.Execute(GalleryDisplayMode.Grid);

        gallerySettings.SetExpandedStretchModeCommand.Execute(mode);
        Dispatcher.UIThread.RunJobs();

        var button = view.FindControl<Button>($"GridStretch{mode}Button")!;
        Assert.True(button.Classes.Contains("current"));
        Assert.Equal(mode, gallerySettings.ExpandedGalleryStretchMode.Value);
        Assert.True(mode is GalleryStretchMode.Square
            ? gallerySettings.IsExpandedStretchSquare.Value
            : gallerySettings.IsExpandedStretchSquareFill.Value);
    }

    [Theory]
    [InlineData(GalleryStretchMode.Uniform, Stretch.Uniform)]
    [InlineData(GalleryStretchMode.Square, Stretch.Uniform)]
    [InlineData(GalleryStretchMode.UniformToFill, Stretch.UniformToFill)]
    [InlineData(GalleryStretchMode.FillSquare, Stretch.UniformToFill)]
    public void ToStretch_MapsEachThumbnailStretch(GalleryStretchMode mode, Stretch expected)
    {
        Assert.Equal(expected, GalleryThumbnailStretch.ToStretch(mode));
    }

    private static AppSettings LoadGallerySetting(double version, string key, int saved)
    {
        var json = $$"""{ "Version": {{version.ToString(CultureInfo.InvariantCulture)}}, "Gallery": { "{{key}}": {{saved}} } }""";
        var loaded = JsonSerializer.Deserialize(json, SettingsGenerationContext.Default.AppSettings);
        return EnsureSettings(loaded!);
    }

    private static GalleryStretchMode GetStretch(AppSettings settings, string key) =>
        key == "DockedGalleryStretchMode"
            ? settings.Gallery!.DockedGalleryStretchMode
            : settings.Gallery!.ExpandedGalleryStretchMode;

    // The Settings window edits the Active Main Window, here the only one, whose gallery settings are given
    private static (WindowGallerySettings Gallery, GallerySettingsView View) ShowGallerySettings()
    {
        // The shared settings save through the delegate, so no test here writes the settings file
        var core = new CoreViewModel(null, _ => new ImageModel(),
            saveGallerySettings: static () => ValueTask.FromResult(true));
        core.GallerySettings.Start();
        var vm = new MainWindowViewModel(core, core.Translation, core.GlobalSettings!, core.GallerySettings);
        vm.WindowSettings.Gallery.Start();
        core.MainWindows.MainWindows.Add(vm);
        core.MainWindows.ActiveWindow.Value = vm;
        var view = new GallerySettingsView();
        var window = new Window { DataContext = core, Content = view };
        window.Show();
        return (vm.WindowSettings.Gallery, view);
    }
}
