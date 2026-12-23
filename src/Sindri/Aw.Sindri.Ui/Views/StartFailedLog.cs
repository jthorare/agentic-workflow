using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Ui.Views;

/// <summary>The log line of a failed app on a head with one view (the same code as the desktop's, other words: it stays open).</summary>
internal static partial class StartFailedLog
{
    /// <summary>SND-UI-004: the app failed and stays open showing <see cref="StartFailedView"/>, since a phone app can't end itself.</summary>
    /// <param name="logger">The app's log.</param>
    /// <param name="exceptionType">The exception's type name (never its message).</param>
    [LoggerMessage(EventId = 4, EventName = "SND-UI-004", Level = LogLevel.Error, Message = "SND-UI-004 the Sindri app failed ({ExceptionType}) and shows the failure")]
    internal static partial void Shown(ILogger logger, string exceptionType);
}
