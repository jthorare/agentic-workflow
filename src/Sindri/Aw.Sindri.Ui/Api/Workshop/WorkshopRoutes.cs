namespace Aw.Sindri.Ui.Api.Workshop;

/// <summary>The paths of the workshop calls (issue 7047).</summary>
internal static class WorkshopRoutes
{
    /// <summary>How a checkout's app starts.</summary>
    internal const string Root = "/sindri/workshop";

    /// <summary>A person's yes to the steps.</summary>
    internal const string Approve = Root + "/approve";

    /// <summary>The start.</summary>
    internal const string Start = Root + "/start";

    /// <summary>The runs.</summary>
    internal const string Runs = Root + "/runs";

    internal static string Workplace(string card, string? pr, IReadOnlyList<string> sessions) =>
        "/sindri/workplace?card=" + Uri.EscapeDataString(card) + (string.IsNullOrEmpty(pr) ? string.Empty : "&pr=" + Uri.EscapeDataString(pr))
        + string.Concat(sessions.Select(static s => "&session=" + Uri.EscapeDataString(s)));

    internal static string Run(string run) => Runs + "/" + Uri.EscapeDataString(run);

    internal static string Stop(string run) => Run(run) + "/stop";

    internal static string Xray(string run) => Run(run) + "/xray";

    internal static string Bootstrap(string run) => Run(run) + "/bootstrap";
}
