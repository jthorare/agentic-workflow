using Aw.Kernel;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The words of the offer to read a repo's pull requests, on the board and on Reviews.</summary>
internal static partial class Labels
{
    /// <summary>Reviews' reason while GitHub is connected and no repo is read.</summary>
    internal const string ReviewsNoRepoRead = "GitHub is connected, but Sindri doesn't read any repo's pull requests yet.";

    /// <summary>The button: "Read pull requests of acme/app".</summary>
    /// <param name="repo">owner/name.</param>
    /// <returns>The words.</returns>
    internal static string ReadPulls(string repo) => "Read pull requests of " + repo;

    /// <summary>The line after the click, until GitHub was read: "Reading pull requests of acme/app. The first read can take a few minutes."</summary>
    /// <param name="repo">owner/name.</param>
    /// <returns>The words.</returns>
    internal static string ReadingPulls(string repo) => $"Reading pull requests of {repo}. The first read can take a few minutes.";

    /// <summary>The click failed: the reason follows.</summary>
    /// <param name="repo">owner/name.</param>
    /// <param name="error">The failure.</param>
    /// <returns>The words.</returns>
    internal static string ReadPullsFailed(string repo, Error error) => $"Couldn't add {repo}. " + InstanceRefused(error);
}
