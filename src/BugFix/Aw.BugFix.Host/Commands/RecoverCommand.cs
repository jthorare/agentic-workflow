using System.Text.Json;
using Aw.BugFix.Core.Ids;
using Aw.BugFix.Features.Recover;

namespace Aw.BugFix.Host.Commands;

/// <summary>The 'recover' command: binds its arguments, calls Recover and maps the result to an exit code.</summary>
internal static class RecoverCommand
{
    internal const string Name = "recover";

    internal static readonly CommandSpec Spec = new(
        "recover --state <new-dir> --from <old-dir> --candidate <id> --baseline-cwd <checkout> [--cwd <checkout>]", ["state", "from", "candidate", "baseline-cwd"], ["cwd"], []);

    internal static async Task<int> Run(CommandLine line, IServiceProvider services, JsonSerializerOptions json) =>
        CandidateId.TryFrom(line["candidate"]!, out var id) // why: a required option.
            ? await CommandOutput.Call<RecoverRequest, RecoverResponse>(services, json, new RecoverRequest(line.StateDirectory, line.FullPath("from"), id, line.FullPath("baseline-cwd"), line.WorkingDirectory)).ConfigureAwait(false)
            : CommandOutput.Usage($"--candidate must be a candidate id like c1 (got \"{line["candidate"]}\")", Spec.Usage);
}
