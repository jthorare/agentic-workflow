using System.Globalization;
using System.Net;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>Who listens on a server's port.</summary>
/// <param name="Address">Where the run itself listens, when nobody else does: only then does an answer come from the server. Null otherwise.</param>
/// <param name="Problem">Why the server can't have the port, as a sentence, or null.</param>
internal sealed record WorkshopPortView(IPAddress? Address, string? Problem)
{
    /// <summary>Gets the view when nobody listens, or nobody can tell who does.</summary>
    internal static WorkshopPortView None { get; } = new(Address: null, Problem: null);

    /// <summary>What is said when a page answers and the program behind it can't be told.</summary>
    internal const string Unknown = "a page answers there, but Sindri can't tell whose program it is: the port belongs to a program of another user, such as a container's (fix: start the server without a container)";

    /// <summary>What is said of a server that wasn't ready in time.</summary>
    /// <param name="path">The path that was asked.</param>
    /// <param name="port">Its port.</param>
    /// <param name="limit">How long Sindri waited.</param>
    /// <param name="status">What the page answered with, without a word on whose it is; null without an answer.</param>
    /// <returns>The sentence.</returns>
    internal static string Late(string path, int port, TimeSpan limit, int? status)
    {
        var minutes = string.Create(CultureInfo.InvariantCulture, $"{limit.TotalMinutes:0.#} minutes");
        return status >= 400
            ? string.Create(CultureInfo.InvariantCulture, $"{path} on port {port} still answers with {status} after {minutes} (fix: name a path that shows a page as \"ready\")")
            : string.Create(CultureInfo.InvariantCulture, $"{path} didn't answer on port {port} in {minutes}") + (status is null ? string.Empty : "; " + Unknown);
    }
}
