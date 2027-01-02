using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Commands;

/// <summary>'sindri board enable-proof-gate &lt;board&gt;': client of POST /sindri/boards/{board}/proof-gate. It exits 0 when the gate is on, 1 when Sindri refused and 2 on an error.</summary>
internal sealed class BoardProofGateVerb(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>>? ensureRunning = null)
{
    internal const string Usage = "board enable-proof-gate <board> [--auto-merge-proven] [--require-sweeps] [--require-live-app-pack] "
        + "[--proof-runner-mode cli|ui-evidence|ui-driver|paired-benchmark] [--json] [--no-start] [--proof-runner-cmd <program> <arguments>...]";

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (Parse(args) is not { Board: { } board } command)
        {
            return await output.Error(SindriErrors.InvalidInput.With("usage: sindri " + Usage
                + " (--proof-runner-cmd takes every word after it, so it comes last; --proof-runner-mode goes with it)")).ConfigureAwait(false);
        }

        var down = ensureRunning is null ? null : await ensureRunning(!command.NoStart, ct).ConfigureAwait(false);
        if (down is not null)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var body = new BoardEndpoints.EnableProofGateBody(command.AutoMerge, command.Sweeps, command.LivePack, command.Runner());
        var answer = await client.Post<BoardEndpoints.EnableProofGateBody, EnableBoardProofGateResponse>(
            "/sindri/boards/" + Uri.EscapeDataString(board) + "/proof-gate", body, ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        return command.Json
            ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text(Text(answer.Value.Value), 0).ConfigureAwait(false);
    }

    private static string Text(EnableBoardProofGateResponse done) => string.Concat(
    [
        $"proof gate on {done.Board.Id.Value} autoMergeProven={(done.Board.AutoMergeProven ? "on" : "off")}\n",
        .. done.Workflows.Select(static w => $"workflow {w.Slug} {(w.Made ? "made" : w.Problem is null ? "kept" : "missing")} {(w.On ? "on" : "off")}\n"),
        .. done.Rules.Select(static r => $"column {r.Column}: {(r.Saved ? "runs " + r.Workflow : "kept its rule")}\n"),
        .. done.Notes.Select(static n => n + "\n"),
    ]);

    private static Parsed? Parse(string[] args)
    {
        var parsed = new Parsed(Board: null);
        for (var at = 0; at < args.Length; at++)
        {
            var next = args[at] switch
            {
                "--auto-merge-proven" => parsed with { AutoMerge = true },
                "--require-sweeps" => parsed with { Sweeps = true },
                "--require-live-app-pack" => parsed with { LivePack = true },
                "--json" => parsed with { Json = true },
                "--no-start" => parsed with { NoStart = true },
                "--proof-runner-mode" when at + 1 < args.Length && ProofRunnerFlags.ModeOf(args[at + 1]) is { } mode => parsed with { Mode = mode },
                // why every word that is left: the command's own flags are its own
                "--proof-runner-cmd" when at + 1 < args.Length => parsed with { Command = args[(at + 1)..] },
                var word when parsed.Board is null && !word.StartsWith("--", StringComparison.Ordinal) => parsed with { Board = word },
                _ => null,
            };
            if (next is null)
            {
                return null;
            }

            parsed = next;
            at = args[at] switch
            {
                "--proof-runner-cmd" => args.Length,
                "--proof-runner-mode" => at + 1,
                _ => at,
            };
        }

        return parsed.Mode is null || parsed.Command is not null ? parsed : null;
    }

    private sealed record Parsed(string? Board, bool AutoMerge = false, bool Sweeps = false, bool LivePack = false, bool Json = false, bool NoStart = false,
        ProofRunnerMode? Mode = null, IReadOnlyList<string>? Command = null)
    {
        internal ProofRunnerConfig? Runner() => Command is { } command ? new ProofRunnerConfig(command, Mode ?? ProofRunnerMode.CliStdout) : null;
    }
}
