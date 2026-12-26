using System.Diagnostics;
using System.Globalization;
using R3;

namespace PicView.Core.DebugTools;

/// <summary>
///     Provides helper methods for logging debug information during development.
/// </summary>
public static class DebugHelper
{
#if DEBUG
    public static bool ShowCacheAdditionsAndRemovals { get; set; }
#endif
    /// <summary>
    /// Logs detailed debug information for an exception, including the class name, method name, message, and stack trace.
    /// This method is intended to be used for development and debugging purposes only.
    /// </summary>
    /// <param name="className">
    /// The name of the class where the exception occurred. Typically passed using <c>nameof(ClassName)</c>.
    /// </param>
    /// <param name="methodName">
    /// The name of the method where the exception occurred. Typically passed using
    /// <c>nameof(MethodName)</c>.
    /// </param>
    /// <param name="exception">The exception that was thrown.</param>
    /// <example>
    /// <code>
    /// catch (Exception ex)
    /// {
    ///     DebugHelper.LogDebug(nameof(MyClass), nameof(MyMethod), ex);
    /// }
    /// </code>
    /// </example>
    [Conditional("DEBUG")]
    public static void LogDebug(string className, string methodName, Exception exception)
    {
        if (exception is null)
        {
            Debug.WriteLine(
                $"\n[{DateTime.Now.ToString("T", CultureInfo.CurrentCulture)}] {className}.{methodName} invalid exception");
            return;
        }
        Debug.WriteLine(
            $"\n[{DateTime.Now.ToString("T", CultureInfo.CurrentCulture)}] {className}.{methodName} exception: {exception.Message}");
        Debug.WriteLine(exception.StackTrace + Environment.NewLine);
    }

    /// <inheritdoc cref="LogDebug(string,string,System.Exception)"/>
    [Conditional("DEBUG")]
    public static void LogDebug(string className, string methodName, string exceptionMessage)
    {
        Debug.WriteLine(
            $"\n[{DateTime.Now.ToString("T", CultureInfo.CurrentCulture)}] {className}.{methodName} exception: {exceptionMessage}");
    }
    
    // Properly handles R3's Action<Result> overload while preserving exact method context
    public static Action<Result> LogError(string className, string methodName) => result =>
    {
#if DEBUG
        if (result is { IsFailure: true, Exception: not null })
        {
            LogDebug(className, methodName, result.Exception);
        }
#endif
    };

    /// <summary>
    /// The same for a subscription that passes its state along, so its lambda can be <c>static</c> and capture
    /// nothing.
    /// </summary>
    /// <example>
    /// <code>
    /// source.Subscribe(this, static (_, self) =&gt; self.Update(),
    ///     DebugHelper.LogError&lt;MyClass&gt;(nameof(MyClass), nameof(Update)));
    /// </code>
    /// </example>
    /// <typeparam name="TState">The type of the state, which cannot be inferred. It is not logged.</typeparam>
    public static Action<Result, TState> LogError<TState>(string className, string methodName) => (result, _) =>
    {
#if DEBUG
        if (result is { IsFailure: true, Exception: not null })
        {
            LogDebug(className, methodName, result.Exception);
        }
#endif
    };
}