using Aw.Sindri.Contracts.Routes;

namespace Aw.Sindri.Ui.Api.Reviews;

/// <summary>The paths of the review calls (review page spec §6.1, §6.2).</summary>
internal static class ReviewRoutes
{
    internal const string List = SindriRoutes.ReviewList;

    /// <summary>POST: save review.login.</summary>
    internal const string Login = SindriRoutes.ReviewLogin;

    /// <summary>POST: read a repo's pull requests.</summary>
    internal const string Repos = SindriRoutes.ReviewRepos;

    /// <summary>GET (?project=) and PUT: one project's review settings (Ph9).</summary>
    internal const string Settings = SindriRoutes.ReviewSettings;

    /// <summary>GET: the settings of <paramref name="project"/> (an id, url-escaped into the query).</summary>
    internal static string SettingsOf(string project) => Settings + "?project=" + Uri.EscapeDataString(project);

    /// <summary>GET: the design library's state and errors.</summary>
    internal const string Library = SindriRoutes.ReviewLibrary;

    /// <summary>POST: add a vault to the library.</summary>
    internal const string LibraryRoots = SindriRoutes.ReviewLibraryRoots;

    /// <summary>POST: turn the aw folder on or off.</summary>
    internal const string LibraryAw = SindriRoutes.ReviewLibraryAw;

    /// <summary>DELETE: remove the vault <paramref name="name"/>, approving the profile change when <paramref name="approve"/>.</summary>
    internal static string LibraryRoot(string name, bool approve) => LibraryRoots + "/" + Uri.EscapeDataString(name) + (approve ? "?approve=true" : "?approve=false");

    /// <summary>GET: the review page model of one PR (<paramref name="repo"/> is owner/name).</summary>
    internal static string Page(string repo, int number) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"/sindri/reviews/{repo}/{number}");

    /// <summary>POST: send a finding of one PR as a fix task.</summary>
    internal static string Fix(string repo, int number) => Page(repo, number) + "/fix";

    internal static string Action(string repo, int number) => Page(repo, number) + "/action";

    /// <summary>POST: one finding as a comment on its line.</summary>
    internal static string Comment(string repo, int number) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"/sindri/reviews/{repo}/{number}/comment");

    /// <summary>POST: submit a pull request review verdict pinned to the expected head SHA.</summary>
    internal static string Submit(string repo, int number) => Page(repo, number) + "/submit";
}
