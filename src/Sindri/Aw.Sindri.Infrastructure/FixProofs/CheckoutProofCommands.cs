using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.FixProofs;

/// <summary>
/// Runs a board's proof command on its own checkout of one commit, outside Sindri's folder. The checkout is a clone that borrows the repo's objects, so no branch or worktree of the repo changes.
/// The command gets no shell, a short list of variables, and a folder to write its pack to. A benchmark runs on two checkouts (<see cref="PairedBenchmarkCommand"/>).
/// </summary>
/// <param name="process">Starts the command.</param>
/// <param name="benchmark">Measures both sides of a pull request.</param>
/// <param name="baselines">The accepted pictures.</param>
internal sealed class CheckoutProofCommands(ProofProcess process, PairedBenchmarkCommand benchmark, IProofBaselines baselines) : IProofCommands
{
    public async ValueTask<Result<ProofCommandRun>> Run(ProofCommandAsk ask, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ask);
        try
        {
            using var folder = new ProofRunFolder();
            return await ProofCheckouts.Head(ask, folder.Head, cancellationToken).ConfigureAwait(false) is { } failed ? failed
                : ask.IsPaired ? await benchmark.Run(ask, folder, cancellationToken).ConfigureAwait(false)
                : await Single(ask, folder, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.ProofStoreUnusable.With(e.Message);
        }
    }

    private async ValueTask<Result<ProofCommandRun>> Single(ProofCommandAsk ask, ProofRunFolder folder, CancellationToken cancellationToken)
    {
        if (ProofStart.Find(ask.Config.Command[0], folder.Head) is not { } program)
        {
            return SindriErrors.ProofToolError.With(
                "The proof command names a program outside the checkout (fix: use a name on PATH, an absolute path, or a path in the repository)");
        }

        var variables = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["SINDRI_PROOF_DIR"] = folder.Written,
            ["SINDRI_PROOF_TARGET_DIR"] = folder.Head,
        };
        if (ask.Repo is { } repo)
        {
            var copied = await baselines.SnapshotForRepo(repo, folder.Baselines, cancellationToken).ConfigureAwait(false);
            if (copied.IsError)
            {
                return copied.Error;
            }

            variables["SINDRI_PROOF_BASELINES_DIR"] = folder.Baselines;
        }

        var start = new ProofStart(program, [.. ask.Config.Command.Skip(1)], folder.Head, variables);
        var ran = await process.Run(ask, start, TimeSpan.FromSeconds(ask.Config.TimeoutSeconds), cancellationToken).ConfigureAwait(false);
        return ran.IsError ? ran.Error : await Collect(ask.Config.Mode, ran.Value, folder.Written, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<ProofCommandRun>> Collect(ProofRunnerMode mode, ToolRun run, string written, CancellationToken cancellationToken)
    {
        var (output, complaint) = process.Said(run);
        var pictures = new Dictionary<ProofSide, ReadOnlyMemory<byte>>();
        if (run.ExitCode != 0)
        {
            return new ProofCommandRun(run.ExitCode, output, complaint, Pack: null, pictures);
        }

        foreach (var (side, file) in new[] { (ProofSide.Old, "before.png"), (ProofSide.New, "after.png") })
        {
            if (await ProofPng.Read(written, file, cancellationToken).ConfigureAwait(false) is { } png)
            {
                pictures[side] = png;
            }
        }

        if (mode is ProofRunnerMode.CliStdout or ProofRunnerMode.PairedBenchmark)
        {
            return new ProofCommandRun(run.ExitCode, output, complaint, Pack: null, pictures);
        }

        var pack = await CanonicalProofPath.Read(written, FileProofPacks.PackFile, PackOutcomeExtractor.MaxBytes, cancellationToken).ConfigureAwait(false);
        return pack.IsError
            ? SindriErrors.ProofToolError.With("The proof command ended with 0 and left no pack.json that can be read in $SINDRI_PROOF_DIR")
            : new ProofCommandRun(run.ExitCode, output, complaint, pack.Value, pictures)
            {
                Visuals = await Visuals(pack.Value, written, cancellationToken).ConfigureAwait(false),
            };
    }

    // the pictures of the screens that the pack names
    private static async ValueTask<Dictionary<(ProofSide, string), ReadOnlyMemory<byte>>> Visuals(
        byte[] pack, string written, CancellationToken cancellationToken)
    {
        var pictures = new Dictionary<(ProofSide, string), ReadOnlyMemory<byte>>();
        foreach (var key in Keys(pack))
        {
            foreach (var side in (ProofSide[])[ProofSide.Old, ProofSide.New])
            {
                if (await ProofPng.Read(written, ProofPng.NameOf(side, key), cancellationToken).ConfigureAwait(false) is { } png)
                {
                    pictures[(side, key)] = png;
                }
            }
        }

        return pictures;
    }

    // why none for a pack that can't be read: whoever reads its outcomes says what is wrong with it
    private static List<string> Keys(byte[] pack)
    {
        try
        {
            using var document = JsonDocument.Parse(pack);
            var visuals = document.RootElement.ValueKind == JsonValueKind.Object ? ProofVisualRules.Read(document.RootElement)
                : Results.Success<IReadOnlyList<ProofVisualReport>>([]);
            return visuals.IsSuccess ? [.. visuals.Value.Select(static v => v.BaselineKey)] : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
