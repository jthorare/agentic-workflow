using Temporalio.Exceptions;

namespace Aw.Sindri.Infrastructure.Workflows;

// The query, the updates and their checks.
internal sealed partial class GraphAgentLoop
{
    /// <summary>What the 'agent-node' query answers while this loop waits on a session.</summary>
    /// <returns>The node, its launch and whether a person holds it, or null.</returns>
    public AgentNodeView? View() => Current is { } wait ? new AgentNodeView(wait.Node.Value, wait.ItemIndex, wait.Launch, wait.TakenOver) : null;

    /// <summary>Takes the node over.</summary>
    /// <param name="call">The node.</param>
    /// <returns>True when this call took it over, false when it already was.</returns>
    public bool TakeOver(AgentNodeCall call)
    {
        var wait = Waiting(call.Node, call.ItemIndex);
        var changed = !wait.TakenOver;
        wait.TakenOver = true;
        return changed;
    }

    /// <summary>Hands the node back.</summary>
    /// <param name="call">The node.</param>
    public void HandBack(AgentNodeCall call) => Waiting(call.Node, call.ItemIndex).TakenOver = false;

    /// <summary>Refuses a handback of a node nobody holds.</summary>
    /// <param name="call">The node.</param>
    public void ValidateHandback(AgentNodeCall call)
    {
        if (!Waiting(call.Node, call.ItemIndex).TakenOver)
        {
            throw Refusal($"node '{call.Node}' is not taken over, so there is nothing to hand back");
        }
    }

    /// <summary>Records the node's report.</summary>
    /// <param name="report">The node and the checked values.</param>
    public void Deliver(AgentNodeDelivery report) => Waiting(report.Node, report.ItemIndex).Report = report;

    /// <summary>Refuses a report for a node not waited on, a second report, and the launched session's report of a node a person holds.</summary>
    /// <param name="report">The node and the checked values.</param>
    public void ValidateReport(AgentNodeDelivery report)
    {
        var wait = Waiting(report.Node, report.ItemIndex);
        if (wait.Report is not null)
        {
            throw Refusal($"node '{report.Node}' was already reported");
        }

        if (wait.TakenOver && !report.Human)
        {
            throw Refusal($"node '{report.Node}' is taken over: only the human reports it (fix: report it from a terminal or the Sindri app, or hand it back)");
        }
    }

    /// <summary>Refuses a takeover of a node not waited on.</summary>
    /// <param name="call">The node.</param>
    public void ValidateTakeover(AgentNodeCall call) => _ = Waiting(call.Node, call.ItemIndex);

    private AgentWait Waiting(string node, int itemIndex) =>
        Current is { } wait && string.Equals(wait.Node.Value, node, StringComparison.Ordinal) && wait.ItemIndex == itemIndex
            ? wait
            : throw Refusal($"the run is not waiting on a run_agent node '{node}'");

    private static ApplicationFailureException Refusal(string message) => new(message, nonRetryable: true);
}
