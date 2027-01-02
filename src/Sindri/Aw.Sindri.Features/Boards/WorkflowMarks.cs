using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Blocks;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.Boards;

/// <summary>The links that say a commit passed its proof or its review. A merge relies on them, so only a workflow's own step writes one (<see cref="WorkflowBoardCardLinker"/>).</summary>
internal static partial class WorkflowMarks
{
    private const string WorkflowActor = "service:workflow";

    /// <summary>Whether <paramref name="reference"/> is such a mark.</summary>
    internal static bool Is(string? reference) => OwnerOnlySteps.IsReserved(reference);

    /// <summary>SND-AUTH-002 when <paramref name="caller"/> may not link <paramref name="reference"/>, else null. The log line leaves the reference's text out.</summary>
    internal static Error? Refusal(CallerContext caller, string? reference, ILogger logger)
    {
        var byWorkflow = caller.Class == CallerClass.Service && string.Equals(caller.Actor, WorkflowActor, StringComparison.Ordinal);
        if (OwnerOnlySteps.ReservedStart(reference) is not { } prefix || byWorkflow)
        {
            return null;
        }

        LogRefused(logger, prefix, caller.Class);
        return SindriErrors.AuthRefused.With($"only a workflow's own step links '{prefix}' to a card; nothing was linked");
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Refused a {Prefix} link from a caller of class {Class}: only a workflow step writes it")]
    private static partial void LogRefused(ILogger logger, string prefix, CallerClass @class);
}
