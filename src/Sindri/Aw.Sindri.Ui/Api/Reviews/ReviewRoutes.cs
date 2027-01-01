namespace Aw.Sindri.Ui.Api.Reviews;

/// <summary>The paths of the review calls (review page spec §6.1, §6.2).</summary>
internal static class ReviewRoutes
{
    internal const string List = "/sindri/reviews";

    /// <summary>POST: save review.login.</summary>
    internal const string Login = "/sindri/reviews/login";

    /// <summary>POST: read a repo's pull requests.</summary>
    internal const string Repos = "/sindri/reviews/repos";

    /// <summary>GET (?project=) and PUT: one project's review settings (Ph9).</summary>
    internal const string Settings = "/sindri/reviews/settings";

    /// <summary>GET: the settings of <paramref name="project"/> (an id, url-escaped into the query).</summary>
    internal static string SettingsOf(string project) => Settings + "?project=" + Uri.EscapeDataString(project);

    /// <summary>GET: the design library's state and errors.</summary>
    internal const string Library = "/sindri/library";

    /// <summary>POST: add a vault to the library.</summary>
    internal const string LibraryRoots = "/sindri/library/roots";

    /// <summary>POST: turn the aw folder on or off.</summary>
    internal const string LibraryAw = "/sindri/library/aw";

    /// <summary>DELETE: remove the vault <paramref name="name"/>, approving the profile change when <paramref name="approve"/>.</summary>
    internal static string LibraryRoot(string name, bool approve) => LibraryRoots + "/" + Uri.EscapeDataString(name) + (approve ? "?approve=true" : "?approve=false");

    /// <summary>GET: the review page model of one PR (<paramref name="repo"/> is owner/name).</summary>
    internal static string Page(string repo, int number) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"/sindri/reviews/{repo}/{number}");

    /// <summary>POST: send a finding of one PR as a fix task.</summary>
    internal static string Fix(string repo, int number) => Page(repo, number) + "/fix";

    /// <summary>POST: run the failed checks of one commit again.</summary>
    internal static string RerunChecks(string repo, int number) => Page(repo, number) + "/rerun-checks";

    internal static string Action(string repo, int number) => Page(repo, number) + "/action";

    /// <summary>POST: one finding as a comment on its line.</summary>
    internal static string Comment(string repo, int number) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"/sindri/reviews/{repo}/{number}/comment");

    /// <summary>POST: submit a pull request review verdict pinned to the expected head SHA.</summary>
    internal static string Submit(string repo, int number) => Page(repo, number) + "/submit";
}
