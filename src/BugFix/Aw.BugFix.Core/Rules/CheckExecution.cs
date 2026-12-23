using Aw.BugFix.Core.Errors;
using Aw.BugFix.Core.Model;
using Aw.BugFix.Core.Ports;
using Aw.Kernel;

namespace Aw.BugFix.Core.Rules;

/// <summary>
/// One run of a test check: the clean-tree and command rules, the run itself and its record. The caller registers the record
/// in the state it keeps (run-test in the bug fix's own, recover in the new one).
/// </summary>
/// <param name="ledger">The run ledger.</param>
/// <param name="files">The file-system port.</param>
/// <param name="locator">The check-file rules.</param>
/// <param name="tree">The work-tree rules.</param>
/// <param name="runner">The check runner.</param>
/// <param name="clock">The clock.</param>
public sealed class CheckExecution(IRunLedger ledger, IFiles files, CheckLocator locator, WorkTree tree, ICheckRunner runner, TimeProvider clock)
{
    /// <summary>Runs <paramref name="command"/> in <paramref name="workingDirectory"/> and writes its record.</summary>
    /// <param name="state">The bug fix whose frozen check and registered runs decide what counts as a clean tree.</param>
    /// <param name="stateDirectory">The state directory the record is written under.</param>
    /// <param name="workingDirectory">The directory the command runs in.</param>
    /// <param name="checkFile">The check file, resolved against the working directory.</param>
    /// <param name="command">The test command (argv).</param>
    /// <returns>The record and its registration, or the rule that refused the run.</returns>
    public Result<(RegisteredRun Run, RunRecord Record)> Execute(BugFixState state, string stateDirectory, string workingDirectory, string checkFile, IReadOnlyList<string> command)
    {
        var checkout = tree.Clean(state, workingDirectory, "commit before running the check so the result maps to a commit");
        var check = checkout.Bind(_ => locator.Locate(workingDirectory, checkFile))
            .Bind(file => Executes(workingDirectory, command, file));
        var sha = check.Bind(file => files.Sha256(file.FullPath));
        if (sha.IsError)
        {
            return sha.Error;
        }

        var slot = ledger.Reserve(stateDirectory, clock.GetUtcNow(), CheckKind.Test);
        if (slot.IsError)
        {
            return slot.Error;
        }

        var before = checkout.Value;
        var exit = runner.Run(command, workingDirectory, slot.Value.Log, slot.Value.DigestKey);
        var after = tree.Snapshot(workingDirectory).Match(static c => c.Untracked, static _ => new Dictionary<string, string>(StringComparer.Ordinal));
        var record = new RunRecord(
            CheckKind.Test, exit.Outcome, before.Head, before.Directory, sha.Value, command, exit.ProgramSha256, exit.Environment, exit.Code, slot.Value.Log,
            LeftoverRule.Left(before.Untracked, after), before.Root);
        return (new RegisteredRun(slot.Value.Record, ledger.Write(slot.Value, record)), record);
    }

    // A dotnet test run names its project, not a test file: say how to pass the check so the command and --check agree.
    private static string ProjectHint(IReadOnlyList<string> command, CheckFile check)
    {
        var project = command.FirstOrDefault(static a => a.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase));
        return command.Count > 1 && command[0].Split('/', '\\')[^1] == "dotnet" && command[1] == "test" && project is not null
            ? $". For dotnet test, pass the test project's .csproj as --project and use the same .csproj as --check (--project {project} and --check {project}), not a test file ({check.RepoPath})"
            : string.Empty;
    }

    // The command must name the check file itself, by a path that resolves to it from the working directory (not inside
    // a shell string, not a same-named file elsewhere), and must execute it.
    private Result<CheckFile> Executes(string workingDirectory, IReadOnlyList<string> command, CheckFile check)
    {
        var named = command.Any(arg => files.RealPath(files.FullPath(workingDirectory, arg)) == check.FullPath);
        if (!named)
        {
            return BugFixErrors.CommandRefused.With($"the command must pass the check file ({check.RepoPath}) as an argument that resolves to it from {workingDirectory}{ProjectHint(command, check)}");
        }

        return CheckCommandRule.Refusal(command) is { } reason ? BugFixErrors.CommandRefused.With(reason) : check;
    }
}
