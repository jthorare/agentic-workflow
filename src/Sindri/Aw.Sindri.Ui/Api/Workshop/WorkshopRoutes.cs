using Aw.Sindri.Contracts.Routes;

namespace Aw.Sindri.Ui.Api.Workshop;

/// <summary>The paths of the workshop calls (issue 7047).</summary>
internal static class WorkshopRoutes
{
    /// <summary>How a checkout's app starts.</summary>
    internal const string Root = SindriRoutes.WorkshopRoot;

    /// <summary>A person's yes to the steps.</summary>
    internal const string Approve = Root + "/approve";

    /// <summary>The start.</summary>
    internal const string Start = Root + "/start";

    /// <summary>The runs.</summary>
    internal const string Runs = Root + "/runs";

    internal static string Run(string run) => Runs + "/" + Uri.EscapeDataString(run);

    internal static string Stop(string run) => Run(run) + "/stop";

    internal static string Xray(string run) => Run(run) + "/xray";

    internal static string Bootstrap(string run) => Run(run) + "/bootstrap";
}
