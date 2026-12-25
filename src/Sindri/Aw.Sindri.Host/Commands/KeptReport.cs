using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Features.CompleteStep;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// An agent's 'workflow complete' while Sindri is stopped (issue 6716). A clean stop is a person's wish and removes the endpoint record, so the command does not start Sindri: it writes the
/// report to the output folder of its launch, which the next start reads for a session that ended without a report. A record that is still there means a crash; that report is sent as before.
/// </summary>
internal static class KeptReport
{
    private const string FactPrefix = "fact:";

    /// <summary>Keeps the report when a launched agent of a workflow step makes it while Sindri is stopped.</summary>
    /// <param name="request">The report.</param>
    /// <param name="environment">The command's environment.</param>
    /// <param name="endpoints">The endpoint record.</param>
    /// <param name="ct">Cancels the write.</param>
    /// <returns>True when the report was kept, false when it has to be sent, and an error when it has to be sent because it could not be kept.</returns>
    internal static async Task<Result<bool>> Keep(CompleteStepRequest request, Func<string, string?>? environment, IEndpointFile endpoints, CancellationToken ct)
    {
        if (!WorkflowRunId.TryFrom(request.Instance, out _) || environment?.Invoke(StepEnvironment.RunDirectory) is not { Length: > 0 } directory)
        {
            return false;
        }

        var record = await endpoints.Read(ct).ConfigureAwait(false);
        return record is { IsError: false, Value: null } ? Write(request, Path.Combine(directory, StepFactWriter.OutputFolder)) : false;
    }

    // The marker comes last, so it never stands for outputs that are not there yet.
    private static Result<bool> Write(CompleteStepRequest request, string folder)
    {
        if (request.Outputs.Keys.FirstOrDefault(static k => !k.Value.StartsWith(FactPrefix, StringComparison.Ordinal)) is { Value: not null } other)
        {
            return SindriErrors.InvalidInput.With($"'{other.Value}' is no output of a workflow step");
        }

        try
        {
            OwnerOnly.EnsureDirectory(folder);
            foreach (var (key, content) in request.Outputs)
            {
                OwnerOnly.WriteAtomically(Path.Combine(folder, key.Value[FactPrefix.Length..]), content.Span);
            }

            OwnerOnly.WriteAtomically(Path.Combine(folder, StepEnvironment.ReportedMarker), Encoding.UTF8.GetBytes(string.Concat(request.Outputs.Keys.Select(static k => k.Value[FactPrefix.Length..] + "\n"))));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)   // boundary: the disk refused, so the report has to be sent
        {
            return KernelErrors.Unavailable.With($"{folder}: {e.Message}");
        }
    }
}
