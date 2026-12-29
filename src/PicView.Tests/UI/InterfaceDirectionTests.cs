using System.Globalization;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using PicView.Avalonia.UI;
using PicView.Core.Localization;
using R3;

namespace PicView.Tests.UI;

/// <summary>
/// The interface is laid out in the direction of PicView's language, and follows it while windows are open.
/// </summary>
[Collection("Sequential")]
public sealed class InterfaceDirectionTests : IDisposable
{
    private readonly LanguageModel _previous = TranslationManager.Translation;

    public InterfaceDirectionTests() => SetDefaults();

    public void Dispose()
    {
        InterfaceDirection.Apply(isRightToLeft: false);
        TranslationManager.LoadLanguage("en");
        TranslationManager.Swap(_previous);
    }

    /// <summary>
    /// Runs <paramref name="test"/> with the interface laid out right to left, and puts it back after. Call on the UI
    /// thread.
    /// </summary>
    internal static void RightToLeft(Action test)
    {
        InterfaceDirection.Apply(isRightToLeft: true);
        try
        {
            test();
        }
        finally
        {
            InterfaceDirection.Apply(isRightToLeft: false);
        }
    }

    [AvaloniaFact]
    public void Apply_OpenWindow_FollowsTheDirection()
    {
        var content = new Border();
        var window = new Window { Content = content };
        window.Show();
        try
        {
            Assert.Equal(FlowDirection.LeftToRight, content.FlowDirection);

            InterfaceDirection.Apply(isRightToLeft: true);
            Assert.Equal(FlowDirection.RightToLeft, content.FlowDirection);

            InterfaceDirection.Apply(isRightToLeft: false);
            Assert.Equal(FlowDirection.LeftToRight, content.FlowDirection);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Start_StoredHebrew_MirrorsBeforeTheLanguageIsLoaded()
    {
        Settings.UIProperties.UserLanguage = "he";

        using var following = InterfaceDirection.Start(new Subject<Unit>(), settingsExists: true);

        var window = new Window();
        window.Show();
        Assert.Equal(FlowDirection.RightToLeft, window.FlowDirection);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("he-IL", FlowDirection.RightToLeft)]
    [InlineData("ar-EG", FlowDirection.RightToLeft)]
    [InlineData("fa-IR", FlowDirection.RightToLeft)]
    // Urdu is written right to left, but PicView has no translation, so it is shown in English
    [InlineData("ur-PK", FlowDirection.LeftToRight)]
    [InlineData("da-DK", FlowDirection.LeftToRight)]
    public void Start_FirstRun_FollowsTheSystemsLanguage(string culture, FlowDirection expected)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(culture);
        try
        {
            using var following = InterfaceDirection.Start(new Subject<Unit>(), settingsExists: false);

            var window = new Window();
            window.Show();
            Assert.Equal(expected, window.FlowDirection);
            window.Close();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [AvaloniaFact]
    public void Start_LanguageChanges_FollowsTheLoadedLanguage()
    {
        Settings.UIProperties.UserLanguage = "en";
        var languageChanged = new Subject<Unit>();
        using var following = InterfaceDirection.Start(languageChanged, settingsExists: true);
        var window = new Window();
        window.Show();
        try
        {
            TranslationManager.LoadLanguage("ar");
            languageChanged.OnNext(Unit.Default);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(FlowDirection.RightToLeft, window.FlowDirection);

            TranslationManager.LoadLanguage("en");
            languageChanged.OnNext(Unit.Default);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(FlowDirection.LeftToRight, window.FlowDirection);
        }
        finally
        {
            window.Close();
        }
    }
}
