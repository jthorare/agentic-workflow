using Aw.Sindri.Core;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// The 'workflow' verb group after the recipe engine: 'complete' stays for a 'run_agent' node's report;
/// top-level 'takeover' and 'handback' are short forms of 'sindri wf takeover|handback &lt;run&gt; &lt;node&gt;'.
/// </summary>
internal static class WorkflowCommandTable
{
    internal const string UsageText =
        "usage: sindri workflow complete <run> --run <token> --outcome <o> [--output <fact>=<file>]... [--nonce <n>] [--json]";

    /// <summary>The top-level short forms: 'sindri takeover' and 'sindri handback'.</summary>
    internal static Task<int> RunShort(string[] args, Output output, WorkflowDesk desk, CancellationToken ct) => args switch
    {
        ["takeover" or "handback"] => output.Error(SindriErrors.InvalidInput.With($"usage: sindri {args[0]} <run> <node> [--item <index>] [--json]")),
        // the short form of 'wf takeover <run> <node>'
        ["takeover", var run, var node, .. var rest] => WfAgentNodeCommand.TakeOver([run, node, .. rest], desk, output, ct),
        ["handback", var run, var node, .. var rest] => WfAgentNodeCommand.HandBack([run, node, .. rest], desk, output, ct),
        ["takeover" or "handback", ..] =>
            output.Error(
                SindriErrors.GraphRunControlsPending.With(
                    $"'{args[0]}' of a workflow instance is gone; a run_agent node uses 'sindri wf {args[0]} <run> <node> [--item "
                        + "<index>]'")),
        _ => output.Error(SindriErrors.UnknownVerb.With($"'{string.Join(' ', args)}' is not a sindri command")),
    };

    /// <summary>Runs one 'workflow' verb.</summary>
    internal static Task<int> Run(string[] args, IServiceProvider services, Output output, WorkflowDesk desk, CancellationToken ct) => args switch
    {
        ["complete", .. var rest] => CompleteCommand.Run(rest, desk, services, output, ct),
        _ => output.Error(SindriErrors.UnknownVerb.With($"'{string.Join(' ', ["workflow", .. args])}' is not a sindri command ({UsageText})")),
    };
}
