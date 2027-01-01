using Aw.Hooks.Core.Errors;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;
using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Hooks.Features.Install;

/// <summary>Handles 'aw-hook install'. An agent whose file can't be changed is reported, and the others are still done.</summary>
/// <param name="files">The agents' configuration files.</param>
/// <param name="environment">Where those files and the dispatcher are.</param>
public sealed class InstallHooksService(IProviderConfigFiles files, IHookEnvironment environment) : IService<InstallHooksRequest, InstallHooksResult>
{
    private const string Rule = "  ==================================================================";

    private static readonly string[] _trustBanner =
    [
        "",
        Rule,
        "  CODEX SKIPS THESE HOOKS UNTIL YOU TRUST THEM AGAIN.",
        "  Open `codex`, run /hooks and trust the aw:* entries.",
        "  `sindri doctor` says when that is still to do.",
        Rule,
        "",
    ];

    /// <inheritdoc />
    public ValueTask<Result<InstallHooksResult>> Handle(InstallHooksRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var unknown = request.Packs?.Where(static p => !HookPacks.Names.Contains(p, StringComparer.Ordinal)).ToList() ?? [];
        if (unknown.Count > 0)
        {
            return ValueTask.FromResult<Result<InstallHooksResult>>(
                HooksErrors.InvalidArgs.With($"Unknown pack '{string.Join(',', unknown)}' (known: {string.Join(',', HookPacks.Names)})."));
        }

        var binary = Dispatcher();
        if (!request.DryRun && !request.Uninstall && !files.IsExecutable(binary))
        {
            return ValueTask.FromResult<Result<InstallHooksResult>>(
                HooksErrors.PartialInstallFailure.With($"{binary} is not there or can't run (fix: ./setup.sh, or scripts/install-cs.sh)."));
        }

        var lines = new List<string>();
        var failures = new List<string>();
        foreach (var provider in request.Providers)
        {
            if (Change(provider, request, binary, lines) is { } failed)
            {
                failures.Add($"{ProviderKindNames.ToWireName(provider)} hooks: {failed.Message} ({failed.Code})");
            }
        }

        return ValueTask.FromResult<Result<InstallHooksResult>>(new InstallHooksResult(lines, failures));
    }

    private Error? Change(ProviderKind provider, InstallHooksRequest request, string binary, List<string> lines)
    {
        var path = ConfigPath(provider, request.TargetDirectory);
        var text = files.Read(path);
        if (text.IsError)
        {
            return text.Error;
        }

        var edit = HookConfigEditor.Apply(text.Value, provider, installed => Plan(installed, request), binary);
        if (edit.IsError)
        {
            return Corrupt(path, edit.Error, request.DryRun);
        }

        var name = $"  {ProviderKindNames.ToWireName(provider)} hooks: ";
        var what = (request.Uninstall ? "removed from " : "registered in ") + path;
        if (!edit.Value.Changed)
        {
            lines.Add(name + "already as wanted in " + path);
            return null;
        }

        if (request.DryRun)
        {
            lines.Add("  [dry-run] would change" + name[1..] + what);
            return null;
        }

        return Write(path, edit.Value, name + what, lines) ?? Banner(provider, request.Uninstall, lines);
    }

    private Error? Write(string path, HookConfigEditor.Edit edit, string done, List<string> lines)
    {
        if (!edit.Strict)
        {
            var copy = files.Backup(path);
            if (copy.IsError)
            {
                return copy.Error;
            }

            lines.Add($"  {path} holds comments; comments inside a replaced entry are only in {copy.Value}");
        }

        var written = files.Write(path, edit.Text);
        if (written.IsError)
        {
            return written.Error;
        }

        lines.Add(done);
        return null;
    }

    private static Error? Banner(ProviderKind provider, bool uninstall, List<string> lines)
    {
        if (provider == ProviderKind.Codex && !uninstall)
        {
            lines.AddRange(_trustBanner);
        }

        return null;
    }

    private Error Corrupt(string path, Error error, bool dryRun)
    {
        var kept = dryRun ? "left it alone"
            : files.Backup(path) is { IsSuccess: true } copy ? $"left it alone and copied it to {copy.Value}"
            : "left it alone";
        return HooksErrors.CorruptProviderConfig.With($"{path} is {error.Message}; {kept}. Fix it, then run setup again");
    }

    // An install adds its packs to what is there, so an opt-in hook stays until someone removes it.
    private HashSet<string> Plan(IReadOnlySet<string> installed, InstallHooksRequest request)
    {
        var wanted = installed.ToHashSet(StringComparer.Ordinal);
        var named = HookPacks.Handlers(request.Packs ?? (request.Uninstall ? HookPacks.Names : HookPacks.Defaults));
        if (request.Uninstall)
        {
            wanted.ExceptWith(named);
            return wanted;
        }

        wanted.UnionWith(named);
        if (environment.GetVariable("AW_NO_PROMPT_SORT") == "1")
        {
            _ = wanted.Remove("prompt-sort");
        }

        if (environment.GetVariable("AW_NO_CLAUDE_BYPASS") == "1")
        {
            _ = wanted.Remove(HookPacks.Permission);
        }

        return wanted;
    }

    // The link every build is installed behind, never this process's own path: that is one build's folder, and an update removes it.
    private string Dispatcher() => Set("AW_HOOK_BIN") ?? (StateDirectory + "/bin/cs/current/aw-hook");

    private string ConfigPath(ProviderKind provider, string? target)
    {
        var (file, variable, home) = provider switch
        {
            ProviderKind.Claude => ("settings.json", "CLAUDE_SETTINGS_FILE", Home + "/.claude"),
            ProviderKind.Codex => ("hooks.json", "CODEX_HOOKS_FILE", Set("CODEX_HOME") ?? (Home + "/.codex")),
            ProviderKind.Cursor => ("hooks.json", "CURSOR_HOOKS_FILE", Home + "/.cursor"),
            ProviderKind.Antigravity => ("hooks.json", "ANTIGRAVITY_HOOKS_FILE", Set("ANTIGRAVITY_CONFIG_DIR") ?? (Home + "/.gemini/config")),
            _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, message: null),
        };
        return target is not null ? Path.Combine(target, file) : Set(variable) ?? Path.Combine(home, file);
    }

    private string StateDirectory => Set("AW_STATE_DIR") ?? (Home + "/.agentic-workflow");

    private string Home => Set("HOME") ?? "";

    private string? Set(string name) => environment.GetVariable(name) is { Length: > 0 } value ? value : null;
}
