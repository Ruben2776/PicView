using ImageMagick;
using PicView.Core.ImageDecoding;
using PicView.Core.Models;
using PicView.Core.Navigation;
using PicView.Core.Svg;
using PicView.Core.ViewModels;
using PicView.Tests.Config;
using PicView.Tests.Navigation;

namespace PicView.Tests.Resizing;

/// <summary>
/// Stands in for what opens the Resize tool: makes its view model as that does, and keeps what the tool asked for.
/// </summary>
internal sealed class ResizeToolStub
{
    /// <summary>Whether the tool asked to be closed.</summary>
    public bool IsClosed { get; private set; }

    /// <summary>The messages shown to the user.</summary>
    public List<string> Messages { get; } = [];

    /// <summary>The path the user picks when asked where to save; null cancels.</summary>
    public string? PickedPath { get; set; }

    /// <summary>How often the user was asked where to save.</summary>
    public int TimesAsked { get; private set; }

    public ResizeImageViewModel CreateFor(MainWindowViewModel mainVm) =>
        new(mainVm.WindowTabs.ActiveTabShown, mainVm.EffectsRenderChanged, mainVm.Core.Writer, (_, _) =>
        {
            TimesAsked++;
            return Task.FromResult(PickedPath);
        }, Messages.Add, () => IsClosed = true);

    /// <summary>
    /// A Main Window whose active tab loaded the file at <paramref name="path"/>, or shows nothing when it is null. The
    /// cache reads each file's size, as a decode would.
    /// </summary>
    public static async Task<(MainWindowViewModel MainVm, TabViewModel Tab)> CreateWindowAsync(string? path)
    {
        var core = new CoreViewModel(null, static file =>
        {
            var info = new MagickImageInfo(file);
            var isSvg = SvgFileReader.HasSvgExtension(file.Name);
            return new ImageModel
            {
                FileInfo = file, PixelWidth = info.Width, PixelHeight = info.Height,
                ImageType = isSvg ? ImageType.Svg : ImageType.Bitmap,
                IsSvgWithoutSize = isSvg && !SvgRewriter.StatesSize(File.ReadAllText(file.FullName))
            };
        });
        core.InitializeNavigation(TestTabServices.For(core.SharedCache), new NavigationService());
        var mainVm = new MainWindowViewModel(core, new TranslationViewModel(),
            GlobalSettingsAccess.Active(StartedSettings.New()), new GallerySharedSettingsViewModel(TestSave.None()));
        var tab = mainVm.WindowTabs.ActiveTab.CurrentValue;
        if (path is not null)
        {
            await tab.Load.LoadAsync(path);
        }

        return (mainVm, tab);
    }
}
