using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards.Settings;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Infrastructure.FixProofs;

/// <summary>
/// Runs a board's proof command: a private clone that borrows the repo's objects, checked out detached at the commit, no shell, and an environment of a few named variables.
/// The agents' worktrees are never used, so what an agent left there can't change the result.
/// </summary>
/// <param name="home">Sindri's folder; each run has a folder of its own under 'proofs/runs'.</param>
/// <param name="runner">Starts the command.</param>
/// <param name="scrubber">Takes secrets out of what a failed command printed.</param>
/// <param name="environment">This process's environment.</param>
internal sealed class CheckoutProofCommands(ISindriHome home, IToolRunner runner, ITextScrubber scrubber, Func<IReadOnlyDictionary<string, string>>? environment = null)
    : IProofCommands
{
    private const int PictureLimit = 5 * 1024 * 1024;

    private const int ErrorShown = 1024;

    private const int ErrorRead = 4096;

    private static readonly TimeSpan _checkout = TimeSpan.FromMinutes(2);

    // how long after the command's own limit its output may take to close: a child it left behind can hold the pipes
    private static readonly TimeSpan _grace = TimeSpan.FromSeconds(30);

    private static readonly string[] _kept =
        ["PATH", "HOME", "USER", "LOGNAME", "LANG", "LC_ALL", "TMPDIR", "TZ", "DOTNET_ROOT", "SSL_CERT_FILE", "SSL_CERT_DIR"];

    private static readonly byte[] _png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public async ValueTask<Result<ProofCommandRun>> Run(ProofCommandAsk ask, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ask);
        var folder = Path.Combine(home.Path, "proofs", "runs", ask.Run);
        var (tree, written) = (Path.Combine(folder, "tree"), Path.Combine(folder, "out"));
        try
        {
            OwnerOnly.EnsureDirectory(folder);
            OwnerOnly.EnsureDirectory(written);
            if (await CheckedOut(ask, tree, cancellationToken).ConfigureAwait(false) is { } failed)
            {
                return failed;
            }

            var ran = await Start(ask, tree, written, cancellationToken).ConfigureAwait(false);
            return ran.IsError ? ran.Error : await Collect(ask.Config.Mode, ran.Value, written, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.ProofStoreUnusable.With(e.Message);
        }
        finally
        {
            Remove(folder);
        }
    }

    private static async ValueTask<Error?> CheckedOut(ProofCommandAsk ask, string tree, CancellationToken cancellationToken)
    {
        if (!FixProof.IsCommit(ask.Head))
        {
            return SindriErrors.ProofHeadMismatch.With("A proof needs a whole commit hash");
        }

        var has = await GitProcess.Run(ask.RepoPath, ["cat-file", "-e", ask.Head + "^{commit}"], cancellationToken).ConfigureAwait(false);
        if (has.Exit != 0)
        {
            var name = string.Create(CultureInfo.InvariantCulture, $"refs/pull/{ask.Pull}/head");
            _ = await GitProcess.Run(ask.RepoPath,
                ["fetch", "--quiet", "--no-tags", "--no-write-fetch-head", "origin", name],
                cancellationToken, budget: _checkout).ConfigureAwait(false);
        }

        // why no hooks and no replaced objects: the tree must be the commit's own, and the checkout must run nothing
        string[] safe = ["--no-replace-objects", "-c", "core.hooksPath=/dev/null"];
        var cloned = await GitProcess.Run(ask.RepoPath,
            [.. safe, "clone", "--quiet", "--local", "--shared", "--no-checkout", "--", ask.RepoPath, tree],
            cancellationToken, budget: _checkout).ConfigureAwait(false);
        var placed = cloned.Exit == 0
            ? await GitProcess.Run(tree, [.. safe, "checkout", "--quiet", "--detach", ask.Head, "--"], cancellationToken, budget: _checkout)
                .ConfigureAwait(false)
            : cloned;
        cancellationToken.ThrowIfCancellationRequested();
        if (placed.Exit != 0)
        {
            return SindriErrors.ProofHeadMismatch.With($"Git could not check out {ask.Head} (fix: push the commit, then run the proof again)");
        }

        var at = await GitProcess.Run(tree, ["rev-parse", "HEAD"], cancellationToken).ConfigureAwait(false);
        return string.Equals(at.Output, ask.Head, StringComparison.OrdinalIgnoreCase)
            ? null
            : SindriErrors.ProofHeadMismatch.With("The checkout is not at the commit that was asked for");
    }

    private async ValueTask<Result<ToolRun>> Start(ProofCommandAsk ask, string tree, string written, CancellationToken cancellationToken)
    {
        if (Program(ask.Config.Command[0], tree) is not { } program)
        {
            return SindriErrors.ProofToolError.With(
                "The proof command names a program outside the checkout (fix: use a name on PATH, an absolute path, or a path in the repository)");
        }

        var limit = TimeSpan.FromSeconds(ask.Config.TimeoutSeconds);
        var options = new ToolRunOptions(Environment: Variables(ask, written), WorkingDirectory: tree, StandardOutputTail: StdoutOutcomeParser.MaxCharacters, StandardErrorTail: ErrorRead);
        ToolRun run;
        try
        {
            run = await Task.Run(() => runner.Run(program, [.. ask.Config.Command.Skip(1)], limit, options, cancellationToken), cancellationToken)
                .WaitAsync(limit + _grace, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            run = ToolRun.TimedOut;
        }

        cancellationToken.ThrowIfCancellationRequested();
        return run.Outcome switch
        {
            ToolOutcome.Exited => run,
            ToolOutcome.TimedOut => SindriErrors.ProofToolError.With(string.Create(CultureInfo.InvariantCulture,
                $"The proof command ran longer than {ask.Config.TimeoutSeconds} s and was stopped")),
            ToolOutcome.Missing => SindriErrors.ProofToolError.With($"The program '{ask.Config.Command[0]}' of the proof command was not found"),
            ToolOutcome.Cancelled or _ => SindriErrors.ProofToolError.With("The proof command was stopped before it ended"),
        };
    }

    private async ValueTask<Result<ProofCommandRun>> Collect(ProofRunnerMode mode, ToolRun run, string written, CancellationToken cancellationToken)
    {
        var pictures = new Dictionary<ProofSide, ReadOnlyMemory<byte>>();
        ReadOnlyMemory<byte>? pack = null;
        if (run.ExitCode == 0)
        {
            foreach (var (side, file) in new[] { (ProofSide.Old, "before.png"), (ProofSide.New, "after.png") })
            {
                var picture = await CanonicalProofPath.Read(written, file, PictureLimit, cancellationToken).ConfigureAwait(false);
                if (picture.IsSuccess && picture.Value.AsSpan().StartsWith(_png))
                {
                    pictures[side] = picture.Value;
                }
            }

            if (mode != ProofRunnerMode.CliStdout)
            {
                var read = await CanonicalProofPath.Read(written, FileProofPacks.PackFile, PackOutcomeExtractor.MaxBytes, cancellationToken)
                    .ConfigureAwait(false);
                if (read.IsError)
                {
                    return SindriErrors.ProofToolError.With("The proof command ended with 0 and left no pack.json that can be read in $SINDRI_PROOF_DIR");
                }

                pack = read.Value;
            }
        }

        // why only then: the outcomes of a proof are scrubbed field by field when they are recorded
        var output = run.ExitCode == 0 ? run.Output : scrubber.Scrub(run.Output);
        return new ProofCommandRun(run.ExitCode, output, Complaint(run.Error), pack, pictures);
    }

    // why in this order: a cut before the scrub could leave half a secret
    private string Complaint(string error)
    {
        var text = SafeText.Escape(scrubber.Scrub(error)).Trim();
        return text.Length <= ErrorShown ? text : text[^ErrorShown..];
    }

    // why: a relative program is looked up from this process's folder, not from the checkout it is meant to come from
    private static string? Program(string named, string tree)
    {
        if (Path.IsPathRooted(named) || !named.Contains('/', StringComparison.Ordinal))
        {
            return named;
        }

        var relative = named.StartsWith("./", StringComparison.Ordinal) ? named[2..] : named;
        var found = CanonicalProofPath.Find(tree, relative);
        return found.IsSuccess ? found.Value : null;
    }

    // every variable of this process but the kept and the named ones is taken out, so no token reaches code from a pull request
    private Dictionary<string, string?> Variables(ProofCommandAsk ask, string written)
    {
        var variables = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var name in environment?.Invoke().Keys ?? Environment.GetEnvironmentVariables().Keys.Cast<string>())
        {
            if (!_kept.Contains(name, StringComparer.Ordinal) && ask.Config.AllowedEnvKeys?.Contains(name, StringComparer.Ordinal) != true)
            {
                variables[name] = null;
            }
        }

        variables["SINDRI_PROOF_CARD"] = ask.Card.Value;
        variables["SINDRI_PROOF_HEAD"] = ask.Head;
        variables["SINDRI_PROOF_DIR"] = written;
        variables["GIT_TERMINAL_PROMPT"] = "0";
        // why: a build server that outlives the command would hold its output open
        variables["MSBUILDDISABLENODEREUSE"] = "1";
        variables["DOTNET_CLI_USE_MSBUILD_SERVER"] = "0";
        return variables;
    }

    private static void Remove(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // a file the command still holds stays behind; the folder's name is never used again
        }
    }
}
