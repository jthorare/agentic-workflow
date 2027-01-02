using System.Diagnostics;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Sandbox.Credentials;

namespace Aw.Sindri.Infrastructure.Sandbox;

#pragma warning disable MA0182 // why: Aw.Sindri.Launch uses it through InternalsVisibleTo, and MA0182 only looks inside this assembly
/// <summary>
/// 'sindri sandbox login' (sandbox spec SB-8): makes the target's agent home 0700, runs 'aw-hook install' and the toolkit's skills installer into it (--target-dir; the skills so a skill Step finds /review and the rest there), then the target's own interactive sign-in
/// on this terminal with CLAUDE_CONFIG_DIR or CODEX_HOME pointing at the home. The toolkit checkout is TOOLKIT_DIR, else '&lt;AW_STATE_DIR or ~/.agentic-workflow&gt;/toolkit'.
/// </summary>
/// <param name="sindriHome">Sindri's own home.</param>
/// <param name="environment">Reads an environment variable.</param>
/// <param name="binDirectory">Where the agent CLI is looked for instead of PATH; null (the product) uses PATH.</param>
/// <param name="isMac">Whether this is macOS, where Claude Code saves the new login in the Keychain; null (the product) asks the OS.</param>
internal sealed class SandboxLoginRunner(string sindriHome, Func<string, string?> environment, string? binDirectory = null, bool? isMac = null) : ISandboxLogin
{
    public async Task<Result<int>> Run(AgentId target, CancellationToken cancellationToken)
    {
        var (provider, variable, signIn) = target.Value switch
        {
            "claude-code" => ("claude", "CLAUDE_CONFIG_DIR", new[] { "claude" }),
            "codex" => ("codex", "CODEX_HOME", ["codex", "login"]),
            _ => (string.Empty, string.Empty, []),
        };
        if (provider.Length == 0)
        {
            return SindriErrors.InvalidInput.With($"'{target.Value}' has no separate login (claude-code and codex do)");
        }

        var home = AgentHomes.For(sindriHome, target);
        OwnerOnly.EnsureDirectory($"{sindriHome.TrimEnd('/')}/agent-homes");
        OwnerOnly.EnsureDirectory(home);

        var toolkit = ToolkitDirectory();
        var hooks = await LinkHooks(provider, home, cancellationToken).ConfigureAwait(false);
        var skills = hooks.IsError || hooks.Value != 0 ? hooks : await LinkSkills(toolkit, home, cancellationToken).ConfigureAwait(false);
        if (skills.IsError || skills.Value != 0)
        {
            return skills;
        }

        if (RemoveStaleLogin(provider, home) is { } failed)
        {
            return failed;
        }

        var signed = await RunOnTerminal(binDirectory is null ? signIn[0] : Path.Combine(binDirectory, signIn[0]), signIn[1..], new Dictionary<string, string?>(StringComparer.Ordinal) { [variable] = home }, cancellationToken).ConfigureAwait(false);
        await PrintNextStep(provider, home, signed).ConfigureAwait(false);
        return signed;
    }

    /// <summary>Registers the guards in the home ('aw-hook install --target-dir'); the result is its exit code, 0 when the hooks are there.</summary>
    private async Task<Result<int>> LinkHooks(string provider, string home, CancellationToken cancellationToken)
    {
        var dispatcher = Path.Combine(StateDirectory(), "bin", "cs", "current", "aw-hook");
        if (!File.Exists(dispatcher))
        {
            return SindriErrors.LaunchLoginUnavailable.With($"the hook program {dispatcher} isn't there (fix: ./setup.sh in the agentic-workflow checkout)");
        }

        var hooks = await RunOnTerminal(
            dispatcher,
            ["install", "--provider", provider, "--target-dir", home, "--packs", "safety,worktree,secrets"],
            new Dictionary<string, string?>(StringComparer.Ordinal) { ["AW_STATE_DIR"] = StateDirectory() },
            cancellationToken).ConfigureAwait(false);
        return hooks.IsError || hooks.Value == 0
            ? hooks
            : SindriErrors.LaunchLoginUnavailable.With(
                $"{dispatcher} install exited {hooks.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}, so {home} has no hooks");
    }

    /// <summary>Links the toolkit's skills into the home ('providers/install-skills.sh --target-dir'); the result is the installer's exit code, 0 when the skills are there.</summary>
    private static async Task<Result<int>> LinkSkills(string toolkit, string home, CancellationToken cancellationToken)
    {
        var installer = Path.Combine(toolkit, "providers", "install-skills.sh");
        if (!File.Exists(installer))
        {
            return SindriErrors.LaunchLoginUnavailable.With($"the skills installer {installer} isn't there (fix: update the toolkit checkout, or set TOOLKIT_DIR to a current one)");
        }

        var linked = await RunOnTerminal("bash", [installer, "--target-dir", home], new Dictionary<string, string?>(StringComparer.Ordinal) { ["TOOLKIT_DIR"] = toolkit }, cancellationToken).ConfigureAwait(false);
        return linked.IsError || linked.Value == 0
            ? linked
            : SindriErrors.LaunchLoginUnavailable.With($"{installer} exited {linked.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}, so {home} has no skills");
    }

    private static async Task PrintNextStep(string provider, string home, Result<int> signed)
    {
        if (signed.IsSuccess && signed.Value == 0 && string.Equals(provider, "codex", StringComparison.Ordinal))
        {
            await Console.Error.WriteLineAsync($"next: open codex with CODEX_HOME={home} and run /hooks to trust the aw:* entries (once)").ConfigureAwait(false);
        }
    }

    // why: on a Mac the new login goes to the Keychain, and a stale file here would keep winning over it; the next Prepare writes the file again from the Keychain
    private Error? RemoveStaleLogin(string provider, string home)
    {
        if (provider != "claude" || !(isMac ?? OperatingSystem.IsMacOS()))
        {
            return null;
        }

        try
        {
            File.Delete(home + "/.credentials.json");
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.LaunchLoginUnavailable.With($"the old login {home}/.credentials.json could not be removed: {e.Message}");
        }
    }

    private string ToolkitDirectory()
    {
        if (environment("TOOLKIT_DIR") is { Length: > 0 } set)
        {
            return set;
        }

        return Path.Combine(StateDirectory(), "toolkit");
    }

    private string StateDirectory() =>
        environment("AW_STATE_DIR") is { Length: > 0 } dir ? dir : Path.Combine(environment("HOME") ?? string.Empty, ".agentic-workflow");

    // No redirection: the child has this terminal.
    private static async Task<Result<int>> RunOnTerminal(string program, IEnumerable<string> arguments, IReadOnlyDictionary<string, string?> extra, CancellationToken cancellationToken)
    {
        var info = ChildEnvironment.Start(program, arguments, extra);
        try
        {
            using var process = Process.Start(info);
            if (process is null)
            {
                return SindriErrors.LaunchLoginUnavailable.With($"{program} did not start");
            }

            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            return process.ExitCode;
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            return SindriErrors.LaunchLoginUnavailable.With($"{program} could not start: {e.Message} (fix: install it and put it on PATH)");
        }
    }
}
