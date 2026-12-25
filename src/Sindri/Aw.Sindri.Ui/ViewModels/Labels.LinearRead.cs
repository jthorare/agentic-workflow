using Aw.Kernel;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels;

// The lines of a failed list read on the Work page's Linear view (#5259).
internal static partial class Labels
{
    /// <summary>The line when the API cannot be reached.</summary>
    internal const string LinearSindriDown = "Sindri isn't answering";

    /// <summary>The line when the list read failed although Sindri is there (#5259).</summary>
    /// <param name="reason">Why, with the code (see <see cref="LinearReadReason"/>).</param>
    /// <returns>"Couldn't load your issues. " and the reason.</returns>
    internal static string LinearReadRefused(string reason) => "Couldn't load your issues. " + reason;

    /// <summary>Why a Linear read failed, in words, with the code (#5259): an error inside Sindri (SND-API-005) and a passed deadline get plain sentences, any other refusal its own detail.</summary>
    /// <param name="error">The failed read's error.</param>
    /// <returns>"Sindri took too long to answer · SND-UI-002".</returns>
    internal static string LinearReadReason(Error error) =>
        string.Equals(error.Code, InternalErrorCode, StringComparison.Ordinal) ? $"Sindri hit an error of its own, and Retry may help · {error.Code}"
        : SindriUiErrors.IsDeadline(error) ? $"Sindri took too long to answer · {error.Code}"
        : InstanceRefused(error);

    private const string InternalErrorCode = "SND-API-005";

    /// <summary>The line where the rows go when no list read has answered yet (#5259).</summary>
    internal const string LinearListUnread = "Couldn't load your issues";

    /// <summary>The card's name when the changes could not be read and it holds none: no count, because none is known.</summary>
    internal const string LinearStripUnread = "Since you last looked";
}
