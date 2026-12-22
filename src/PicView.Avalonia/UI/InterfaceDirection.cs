using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Threading;
using PicView.Core.DebugTools;
using PicView.Core.Localization;
using R3;

namespace PicView.Avalonia.UI;

/// <summary>
/// The direction the interface is laid out in: that of PicView's language, not the system's. Every window, menu and
/// tooltip takes it from one resource in its theme, so a language change turns the open ones too. What shows an image
/// stays left to right (ADR-0058).
/// </summary>
public static class InterfaceDirection
{
    /// <summary>
    /// The application resource with the <see cref="FlowDirection"/>, read by the themes. It is missing until a right
    /// to left language is used, which leaves everything at the default, left to right.
    /// </summary>
    public const string ResourceKey = "InterfaceFlowDirection";

    /// <summary>
    /// Lays the interface out for the stored language, and follows the language from then on. Call on the UI thread,
    /// before the first window is made; the language itself is loaded later, on another thread.
    /// </summary>
    /// <param name="languageChanged">Fires when a language has been loaded, on any thread.</param>
    /// <param name="settingsExists">False on the first run, where PicView's language is the system's.</param>
    public static IDisposable Start(Observable<Unit> languageChanged, bool settingsExists)
    {
        Apply(settingsExists
            ? TranslationManager.IsRightToLeftLanguage(Settings.UIProperties.UserLanguage)
            : IsSystemLanguageRightToLeft());
        // This thread's dispatcher, read here: a language that loads as the app ends would otherwise be the first to ask
        // for the next one, as between two tests, and make its own thread the UI thread
        return languageChanged.Subscribe(Dispatcher.UIThread, static (_, dispatcher) => Follow(dispatcher),
            DebugHelper.LogError<Dispatcher>(nameof(InterfaceDirection), nameof(Start)));
    }

    private static void Follow(Dispatcher dispatcher)
    {
        if (dispatcher.CheckAccess())
        {
            Apply(TranslationManager.IsRightToLeft);
            return;
        }

        dispatcher.Post(static () => Apply(TranslationManager.IsRightToLeft), DispatcherPriority.Send);
    }

    /// <summary>
    /// Lays every window out in the direction, the open ones at once. Call on the UI thread.
    /// </summary>
    public static void Apply(bool isRightToLeft)
    {
        if (Application.Current is not { } application)
        {
            return;
        }

        var direction = isRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        var current = application.Resources.TryGetValue(ResourceKey, out var value) && value is FlowDirection shown
            ? shown
            : FlowDirection.LeftToRight;
        // Setting a resource makes every open window look its resources up again
        if (current != direction)
        {
            application.Resources[ResourceKey] = direction;
        }
    }

    // The languages are listed from disk only for a right to left system, to see if PicView has its language
    private static bool IsSystemLanguageRightToLeft() =>
        CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft &&
        TranslationManager.IsRightToLeftLanguage(TranslationManager.DetermineCorrectLanguage());
}
