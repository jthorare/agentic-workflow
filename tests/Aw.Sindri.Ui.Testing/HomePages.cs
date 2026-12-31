using Aw.Sindri.Contracts;
using Aw.Sindri.Contracts.Home;

namespace Aw.Sindri.Ui.Testing;

/// <summary>Home reads for the filters, the decision rows and the source line (issue 5250), as GET /sindri/home serves them.</summary>
internal static class HomePages
{
    /// <summary>When the reads happen.</summary>
    internal static DateTimeOffset Now { get; } = new(2026, 12, 17, 9, 10, 0, TimeSpan.Zero);

    /// <summary>One page with these open rows and every source read.</summary>
    /// <param name="rows">The rows, in ranked order.</param>
    /// <returns>The page.</returns>
    internal static HomeView Of(params IReadOnlyList<HomeRowView> rows) =>
        new(new AsOfView(1, 1, Now, Rebuilding: false, Stalled: false), new HomeCountsView(rows.Count, 0, 0, 0), rows, [], Cursor: null, [], [Read("workflow-questions"), Read("home-runs")]);

    /// <summary>A source that was read a minute ago.</summary>
    /// <param name="name">The source's name.</param>
    /// <returns>Its health.</returns>
    internal static HomeSourceHealthView Read(string name) => new(name, "ok", Now.AddMinutes(-1));

    /// <summary>A row of any kind but a decision.</summary>
    /// <param name="id">The row's id.</param>
    /// <param name="kind">Its kind.</param>
    /// <param name="repo">Its repo, or null.</param>
    /// <param name="blocks">How many objects wait behind it.</param>
    /// <returns>The row.</returns>
    internal static HomeRowView Row(string id, string kind = "review-requested", string? repo = null, int blocks = 0) =>
        new(id, 1, kind, "needs-you", "Title of " + id, [new HomeFactView("why", "asking")], "you", Now.AddMinutes(-20), new HomeRankView(blocks, 5, 1, 1), [], [], "open", SnoozeUntil: null, DoneAt: null, [], new HomeSourceView("test", Now, Connection: null), repo);

    /// <summary>A workflow question that is a decision row.</summary>
    /// <param name="id">The row's id.</param>
    /// <param name="repo">Its repo, or null.</param>
    /// <param name="project">Its project, or null.</param>
    /// <param name="places">How many places ask for it.</param>
    /// <param name="urgency">Its urgency.</param>
    /// <returns>The row.</returns>
    internal static HomeRowView Decision(string id, string? repo = null, string? project = null, int places = 1, string urgency = "blocking") =>
        Row(id, "question", repo) with
        {
            Facts = [new HomeFactView("why", "question"), new HomeFactView("object", "nightly@3:12"), new HomeFactView("from", "workflow nightly")],
            Decision = new HomeDecisionView([.. Enumerable.Range(1, places).Select(static n => new HomeSurfaceView("workflow-questions", "q" + n.ToString(System.Globalization.CultureInfo.InvariantCulture)))], urgency, "Answer the question", project),
        };
}
