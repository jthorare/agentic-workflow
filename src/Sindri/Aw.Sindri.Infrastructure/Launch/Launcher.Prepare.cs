using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launch.Argv;
using Aw.Sindri.Core.Sandbox.Plan;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>The launch's files and argv (the part of <see cref="Launcher"/> that prepares a start and cleans up after one).</summary>
internal sealed partial class Launcher
{
    private async ValueTask<Result<Prepared>> Prepare(LaunchRequest request, AgentEntry entry, bool sandboxEnabled, CancellationToken cancellationToken)
    {
        var fetched = await FetchPrForLaunch(request, cancellationToken).ConfigureAwait(false);
        if (fetched.IsError)
        {
            return fetched.Error;
        }

        var (effective, pr) = fetched.Value;
        var created = effective.Worktree is { } expected && !Directory.Exists(expected);
        var located = await WorkDirectory(effective, pr?.Head, cancellationToken).ConfigureAwait(false);
        if (located.IsError)
        {
            return located.Error;
        }

        var workDir = located.Value;
        if (created && effective.Worktree is { } made && LaunchWorktree.IsTrial(effective))
        {
            _trialTrees[effective.Launch] = (effective.RepoPath, made);   // removed when the launch ends, whatever the outcome (Cleanup)
        }

        if (await GuardAndPrepare(effective, entry, (workDir, created), sandboxEnabled, cancellationToken).ConfigureAwait(false) is { } refusedStart)
        {
            return refusedStart;   // the guard's refusal, or SND-LAUNCH-021 (a step failure; nothing started)
        }

        try
        {
            return await WriteStepFiles(effective, workDir, sandboxEnabled, cancellationToken).ConfigureAwait(false) is { } refused
                ? refused
                : await Assemble(effective, entry, (workDir, pr), sandboxEnabled, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return KernelErrors.Unavailable.With($"the launch's files could not be written: {e.Message}");
        }
    }

    // Fetch the PR head before creating a fresh worktree so PR-scoped skill runs start directly at the PR head commit on their own local branch.
    private static async ValueTask<Result<(LaunchRequest Request, FetchedPr? Pr)>> FetchPrForLaunch(LaunchRequest request, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(request.RepoPath))
        {
            return (request, null);
        }

        var pr = await PrHeadFetch.For(request, cancellationToken).ConfigureAwait(false);
        if (pr.IsError)
        {
            return pr.Error;
        }

        var effective = request.PrHeadBranch is null && pr.Value?.HeadBranch is { Length: > 0 } fetchedHeadBranch
            ? request with { PrHeadBranch = fetchedHeadBranch }
            : request;
        return (effective, pr.Value);
    }

    /// <summary>The argv, the secret and the sandbox of a start, once its files are written and the PR (if any) is fetched.</summary>
    private async ValueTask<Result<Prepared>> Assemble(LaunchRequest request, AgentEntry entry, (string WorkDir, FetchedPr? Pr) located, bool sandboxEnabled, CancellationToken cancellationToken)
    {
        var composed = await Compose(request, entry, located.WorkDir, sandboxEnabled, cancellationToken).ConfigureAwait(false);
        if (composed.IsError)
        {
            return composed.Error;
        }

        WriteCaptureRule(request.Launch, entry);
        var prior = await MintSecret(request.Launch, cancellationToken).ConfigureAwait(false);
        var env = await Environment(request, located.WorkDir, located.Pr?.Branch, cancellationToken).ConfigureAwait(false);
        if (!sandboxEnabled && request is { Attended: true, Worktree: { } own })
        {
            env[LaunchEnvironment.Worktree] = own;   // the pre-push guard acts only where this is set; with a sandbox the plan sets it
        }

        var confined = sandboxEnabled
            ? await Confine(request, composed.Value.Argv, env, composed.Value.Session, cancellationToken).ConfigureAwait(false)
            : Results.Success(new Confined(composed.Value.Argv, env, Summary: null));
        if (confined.IsError)
        {
            return confined.Error;   // a refusal carries its SND-LAUNCH-014..017 or -020 code; Start cleans up (and releases) after it
        }

        return new Prepared(located.WorkDir, confined.Value.Argv, confined.Value.Env, composed.Value.Session?.Value) { PriorHash = prior, Seed = composed.Value.Seed, Sandbox = confined.Value.Summary, SandboxRunArea = confined.Value.RunArea, PrHead = located.Pr?.Head };
    }

    /// <summary>Mints the launch's secret and writes its hash; returns the hash file as it was before (a live session of this launch may own it), or null when there was none.</summary>
    private async ValueTask<byte[]?> MintSecret(LaunchId launch, CancellationToken cancellationToken)
    {
        var secret = LaunchSecrets.Mint();
        var hashFile = LaunchSecrets.PathFor(parts.Options.SecretsDirectory, launch);
        var prior = File.Exists(hashFile) ? await File.ReadAllBytesAsync(hashFile, cancellationToken).ConfigureAwait(false) : null;
        LaunchSecrets.Write(parts.Options.SecretsDirectory, launch, secret);
        return prior;
    }

    /// <summary>The Step's declared read facts, in its run directory before the session starts; the first refusal, else null.</summary>
    private async ValueTask<Error?> WriteStepFiles(LaunchRequest request, string workDir, bool sandboxEnabled, CancellationToken cancellationToken)
    {
        MakeRunDirectory(request, sandboxEnabled);
        return await WriteFacts(request, workDir, cancellationToken).ConfigureAwait(false) ?? await WriteOutputFolder(request, workDir, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>SB17: the Step's own run directory under Sindri's home (0700), made before its files and before the sandbox checks that it exists; nothing without a home (the run directory is then the worktree).</summary>
    private void MakeRunDirectory(LaunchRequest request, bool sandboxEnabled)
    {
        var directory = request.Attended
            ? !sandboxEnabled ? null : AttendedOpen.RunDirectory(parts.Options.SindriHome, request.Launch)   // why: the sandbox plan keeps its files here (sandbox spec 3.9)
            : parts.Options.SindriHome is null ? null : StepEnvironment.RunDirectoryOf(request, parts.Options.SindriHome);
        if (directory is not null)
        {
            OwnerOnly.EnsureDirectory(directory);
        }
    }

    /// <summary>The folder the Step's outputs go to, made and excluded from git before the session starts (an attended launch has no Step and no outputs).</summary>
    private async ValueTask<Error?> WriteOutputFolder(LaunchRequest request, string workDir, CancellationToken cancellationToken) =>
        request is { Attended: false, Step: not null }
            ? await StepFactWriter.Outputs(StepEnvironment.For(request, parts.Options.SindriHome).GetValueOrDefault(StepEnvironment.RunDirectory, workDir), cancellationToken).ConfigureAwait(false)
            : null;

    /// <summary>The Step's declared read facts, as files in its run directory before the session starts (an attended launch has none, as it has no bundle: a human open has no Step directory and no brief to name the files); an error when a name is refused.</summary>
    private async ValueTask<Error?> WriteFacts(LaunchRequest request, string workDir, CancellationToken cancellationToken) =>
        request is { Attended: false, Step.Facts: { Count: > 0 } facts }
            ? await StepFactWriter.Write(StepEnvironment.For(request, parts.Options.SindriHome).GetValueOrDefault(StepEnvironment.RunDirectory, workDir), facts, cancellationToken).ConfigureAwait(false)
            : null;

    /// <summary>Where the session runs: the holdout evaluator's own scratch checkout at the head sha (removed with the launch, LN-LCH2), else the launch's worktree or the repo.</summary>
    private async ValueTask<Result<string>> WorkDirectory(LaunchRequest request, string? prStartRef, CancellationToken cancellationToken)
    {
        if (request.Evaluator is not { } evaluator)
        {
            return await LaunchWorktree.Ensure(parts.Worktrees, request, cancellationToken, prStartRef).ConfigureAwait(false) is { } missing ? missing : request.Worktree ?? request.RepoPath;
        }

        if (request.Attended || request.Step?.Policy is null)
        {
            return SindriErrors.RequestInvalid.With("the holdout evaluator launches unattended and with a policy (fix: build the request with AgentLaunches.EvaluatorRequestFor)");
        }

        return await parts.Scratch.Create(request.RepoPath, ScratchPath(request.Launch), evaluator.HeadSha, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<(IReadOnlyList<string> Argv, SessionId? Session, string Seed)>> Compose(LaunchRequest request, AgentEntry entry, string workDir, bool sandboxEnabled, CancellationToken cancellationToken)
    {
        var step = Denying(request.Attended ? null : request.Step, request, entry, workDir);
        var policyFile = step?.Policy is { } policy ? await PolicyFile(entry, request.Launch, workDir, policy, cancellationToken).ConfigureAwait(false) : Results.Success<string?>(value: null);
        if (policyFile.IsError)
        {
            return policyFile.Error;
        }

        var policyPath = policyFile.Value;
        var session = request.Mode == LaunchMode.Resume && request.Resume is { } resumed ? resumed : PreChosen(entry);
        var card = await CardData(request, entry, workDir, cancellationToken).ConfigureAwait(false);
        if (card.IsError)
        {
            return card.Error;
        }

        var seed = SeedFor(request, step, card.Value.SeedNote);
        var (staged, stagedArguments) = McpLaunchConfig.Prepare(McpLaunchConfig.FormFor(entry.McpForm, sandboxEnabled), entry.McpForm == McpForm.None ? null : ForStep(await parts.McpFor(request.RepoPath, cancellationToken).ConfigureAwait(false), request), parts.Options.LaunchDirectory, request.Launch);
        var (mcpPath, mcpArguments) = InSessionHome(staged, stagedArguments, request.Launch, sandboxEnabled);
        var built = ArgvBuilder.Build(entry, request.Mode, new ArgvInputs(request.Item, workDir, SessionName(request.Launch), seed, session, mcpPath, step, policyPath) { ByPerson = request.ByPerson });
        if (built.IsError)
        {
            return built.Error;
        }

        IReadOnlyList<string> argv = [.. McpLaunchConfig.Join(built.Value, mcpArguments, parts.Warn), .. PersonsHooks(request, entry), .. card.Value.Flags];
        return (argv, session, seed);
    }

    // #2151: a sandboxed agent is given a place in its read-only session home; the sandbox moves the staged file there once it has made the home, as it does a policy file
    // (on Seatbelt both go to the run area's agent-files folder instead, and the sandbox points the argv there, #6167);
    // the Sindri-home mask hides launch/, where the file is staged.
    private (string? Path, IReadOnlyList<string> Arguments) InSessionHome(string? staged, IReadOnlyList<string> arguments, LaunchId launch, bool sandboxEnabled)
    {
        if (staged is null || !sandboxEnabled || parts.Options.SindriHome is not { } home)
        {
            return (staged, arguments);
        }

        var inside = McpLaunchConfig.PathFor(SessionHomePaths.For(home, launch), launch);
        return (inside, [.. arguments.Select(a => string.Equals(a, staged, StringComparison.Ordinal) ? inside : a)]);
    }

    /// <summary>The Step with its denied paths added: the other worktrees and the holdout store. Only a form that can express a denied read gets them, since a codex entry would refuse the whole Step with SND-LAUNCH-013.</summary>
    private StepArgs? Denying(StepArgs? step, LaunchRequest request, AgentEntry entry, string workDir)
    {
        if (step?.Policy is not { } stated)
        {
            return step;
        }

        if (request.Evaluator is not null)
        {
            // The evaluator's scratch checkout is the one path it writes, and its set is the one holdout path it reads: the store is not denied wholesale (no
            // Sindri home passed), and its policy already names the phase worktree and the set. Another form is refused by the argv builder (SND-LAUNCH-013).
            return step with { Policy = stated with { WritablePath = workDir } };
        }

        if (entry.PolicyForm is not (PolicyForm.ClaudeSettingsFile or PolicyForm.CursorConfig))
        {
            return step;
        }

        var siblings = request.Worktree is null ? [] : SiblingWorktrees(workDir);
        return step with { Policy = stated with { DeniedPaths = [.. stated.DeniedPaths ?? [], .. StepDenials.For(workDir, siblings, parts.Options.SindriHome)] } };
    }

    /// <summary>The Sindri worktrees beside <paramref name="workDir"/> ('sindri-*' under the same parent), which a Step must not read.</summary>
    private static string[] SiblingWorktrees(string workDir)
    {
        var parent = Path.GetDirectoryName(workDir.TrimEnd('/', '\\'));
        try
        {
            return parent is not null && Directory.Exists(parent) ? [.. Directory.EnumerateDirectories(parent, "sindri-*")] : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];   // nothing readable beside it to name
        }
    }

    /// <summary>The launch seed: a graph node has no ledger item in views.db, so it gets the step seed alone; every other launch keeps the item seed first.</summary>
    private static string SeedFor(LaunchRequest request, StepArgs? step, string? cardNote = null) =>
        request.CardFile is not null || request.ByPerson ? WithCardNote(request.Opening ?? string.Empty, cardNote)
        : request.Node is not null && step is not null ? StepSeed(step).TrimStart() : ArgvBuilder.Seed(request.Item) + StepSeed(step) + (request.Opening is { } first ? " " + first : string.Empty);

    /// <summary>What an unattended launch adds to the seed: which Step it is, then the Step's brief when it has one (engine P8 F13).</summary>
    private static string StepSeed(StepArgs? step) =>
        step is null ? string.Empty : $" This is the {step.Ref.State} step, block {step.Ref.Block}." + (step.Brief is { Length: > 0 } brief ? " " + brief : string.Empty);

    /// <summary>The session id an entry in 'pre-chosen-uuid' mode is told to use, else none (an id reported later is recorded then, launcher L-9).</summary>
    // An agent Step's launch (the request has Step arguments, an instance and a run) tells the endpoint which instance and run it is; a plain session keeps the repo alone.
    private static McpTarget? ForStep(McpTarget? target, LaunchRequest request) =>
        target is not null && request.Step is not null && request.Instance is { } instance && request.Run is { } run ? target with { Instance = instance.Value, Run = run.Value } : target;

    private static SessionId? PreChosen(AgentEntry entry) => entry.SessionIdMode == SessionIdMode.PreChosenUuid ? SessionId.From(Guid.NewGuid().ToString("D")) : null;

    /// <summary>The capture rule 'session wrap' reads for an entry whose CLI reports its own id (launcher L-9): 0600, no secret in it.</summary>
    private void WriteCaptureRule(LaunchId launch, AgentEntry entry)
    {
        if (entry.SessionIdMode != SessionIdMode.Reported)
        {
            return;
        }

        OwnerOnly.EnsureDirectory(parts.Options.LaunchesDirectory);
        var rule = new CaptureRule(entry.SessionIdPattern, entry.ReportedNewestFile, entry.IdCapture);
        OwnerOnly.WriteAtomically(Path.Combine(parts.Options.LaunchesDirectory, LaunchFiles.CaptureName(launch)), AwJson.Serialize(rule, _captureJson));
    }

    private async ValueTask<Dictionary<string, string>> Environment(LaunchRequest request, string workDir, string? prBranch, CancellationToken cancellationToken)
    {
        var env = new Dictionary<string, string>(StepEnvironment.For(request, parts.Options.SindriHome), StringComparer.Ordinal)
        {
            ["AW_SINDRI_CHILD"] = "1",
            ["AW_SINDRI_ITEM"] = request.Item.Value,
            ["AW_SINDRI_LAUNCH"] = request.Launch.Value,
            ["AW_SINDRI_LAUNCH_SECRET_FILE"] = LaunchSecrets.SecretPathFor(parts.Options.SecretsDirectory, request.Launch),   // the path only: the secret itself never sits in a tmux command line
        };
        if (parts.Options.SindriHome is { } home)
        {
            env["AW_SINDRI_HOME"] = home;
        }

        if (prBranch is not null)
        {
            env[PrReference.BranchVariable] = prBranch;   // the branch the host fetched the PR head to; the session reads it with git
        }

        if (request.PrHeadBranch is { } prHead && PrReference.IsAllowedPushTarget(prHead))
        {
            env[PrReference.HeadBranchVariable] = prHead;
        }

        if (request.Attended || request.Step is null)
        {
            return env;
        }

        return new Dictionary<string, string>(LaunchEnvironment.Scrub(env, workDir, await parts.ReviewCredentialVariables(cancellationToken).ConfigureAwait(false)), StringComparer.Ordinal);
    }
}
