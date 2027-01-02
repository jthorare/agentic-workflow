using Aw.Kernel.Json;
using Aw.Sindri.Core.Execution;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// The 0600 settings file behind the 'claude-settings-file' policy form (launcher L-17(a), owner 2026-10-17): the launcher renders the target-neutral
/// <see cref="StepPolicy"/> and deletes the file with the launch. ReadOnly is plan mode plus the allow-list and the one writable path; Plan is plan mode
/// with no write rules; Default sets no mode and adds the allow-list and the writable path.
/// </summary>
internal static class StepPolicyFile
{
    private static readonly System.Text.Json.JsonSerializerOptions _json = AwJson.CreateOptions(LauncherJsonContext.Default, indented: true);

    /// <summary>The file's text for <paramref name="policy"/>.</summary>
    /// <param name="policy">The Step's policy.</param>
    /// <param name="sandbox">The sandbox plan's contribution (its rules, 'dontAsk', bypass disabled, the CLI's own sandbox switch), or null for an unconfined launch.</param>
    /// <returns>The settings JSON.</returns>
    internal static byte[] Render(StepPolicy policy, SandboxPolicyOverlay? sandbox = null)
    {
        ArgumentNullException.ThrowIfNull(policy);
        var allow = new List<string>(policy.AllowedTools);
        string[]? directories = null;
        if (policy.Mode != StepPermissionMode.Plan && policy.WritablePath is { } path)
        {
            allow.AddRange([$"Edit(/{path}/**)", $"Write(/{path}/**)"]);
            directories = [path];
        }

        var deny = Denied(policy, ref directories);
        var permissions = new ClaudePermissions(allow)
        {
            Deny = deny.Count == 0 ? null : [.. deny],
            DefaultMode = policy.Mode == StepPermissionMode.Default ? null : "plan",
            AdditionalDirectories = directories,
        };
        var document = Document(permissions, policy, sandbox) with { SkipDangerousModePermissionPrompt = policy.Mode == StepPermissionMode.Default ? true : null };
        return [.. AwJson.Serialize(document, _json), .. "\n"u8];
    }

    // what the session may not call or touch; a read-only path is also a directory it can read
    private static List<string> Denied(StepPolicy policy, ref string[]? directories)
    {
        var deny = new List<string>(policy.DeniedTools ?? []);   // a bare tool name takes the tool out of the session, in every permission mode (issue 6647)
        foreach (var denied in policy.DeniedPaths ?? [])
        {
            deny.AddRange([$"Read(/{denied}/**)", $"Edit(/{denied}/**)"]);
        }

        foreach (var readOnly in policy.ReadOnlyPaths ?? [])
        {
            deny.Add($"Edit(/{readOnly}/**)");   // readable through the directory, never edited
            directories = [.. directories ?? [], readOnly];
        }

        return deny;
    }

    private static ClaudeSettingsDocument Document(ClaudePermissions permissions, StepPolicy policy, SandboxPolicyOverlay? sandbox) => sandbox is null
        ? new ClaudeSettingsDocument(permissions, HooksOf(policy))
        : new ClaudeSettingsDocument(SandboxPolicyFiles.Merge(permissions, policy.Mode, sandbox), HooksOf(policy))
        {
            Sandbox = new ClaudeSandbox(sandbox.InnerSandboxOn),
        };

    // why: a resumed session's launch belongs to no step, so the column's lines can reach it and bring the brief; an agent that works for its step gets none (issue 6858)
    private static ClaudeHooks HooksOf(StepPolicy policy) =>
        policy.ResumeHook ? TurnHooks(policy.TurnMarkers, column: true) with { SessionStart = ResumedThenStarted } : TurnHooks(policy.TurnMarkers);

    // why: the start mark too, for nothing is typed into a resumed agent before it reports
    private static ClaudeHookGroup[] ResumedThenStarted => [new ClaudeHookGroup([new ClaudeHookCommand("command", TurnHookCommands.Resumed)]) { Matcher = "resume" }, .. StartOnly];

    // The Step's session tells Sindri when its turn ends and starts through marker files (TurnHookCommands); Claude Code runs them as settings hooks.
    // StopFailure, which runs instead of Stop when an API error ends the turn, touches .turn-failed.
    private static ClaudeHooks TurnHooks(bool markers, bool column = false)
    {
        static ClaudeHookGroup[] Run(string command) => [new ClaudeHookGroup([new ClaudeHookCommand("command", command)])];
        return new ClaudeHooks(
            Stop: Run(TurnHookCommands.Stop),
            StopFailure: Run(TurnHookCommands.StopFailure),
            UserPromptSubmit: Run(TurnHookCommands.Prompt(markers, column)),
            PreToolUse: Run(TurnHookCommands.PreTool),
            PostToolUse: Run(TurnHookCommands.PostTool),
            PostToolUseFailure: Run(TurnHookCommands.PostTool))
        {
            SessionStart = Run(TurnHookCommands.Started),
        };
    }

    private static ClaudeHookGroup[] StartOnly => [new ClaudeHookGroup([new ClaudeHookCommand("command", TurnHookCommands.Started)])];

    /// <summary>Where the settings file of a session a person opened fresh lives; its own name, for such a session reports no turns.</summary>
    internal static string StartPathFor(string directory, LaunchId launch) => Path.Combine(directory, launch.Value + ".start.json");

    /// <summary>Writes the settings file of a session a person opens fresh: the one start hook and nothing else.</summary>
    internal static string WriteStart(string directory, LaunchId launch)
    {
        OwnerOnly.EnsureDirectory(directory);
        var path = StartPathFor(directory, launch);
        OwnerOnly.WriteAtomically(path, [.. AwJson.Serialize(new ClaudeSettingsDocument(Permissions: null, new ClaudeHooks { SessionStart = StartOnly }), _json), .. "\n"u8]);
        return path;
    }

    /// <summary>Writes the Mate's settings file: a hook touches <paramref name="report"/> when the session starts, and <paramref name="limit"/> stands while the last turn ended at a usage limit.</summary>
    internal static string WriteMate(string path, string report, string limit)
    {
        static ClaudeHookGroup[] Run(string command) => [new ClaudeHookGroup([new ClaudeHookCommand("command", command)])];
        var hooks = new ClaudeHooks(StopFailure: Run(TurnHookCommands.TouchAtLimit(limit)), UserPromptSubmit: Run(TurnHookCommands.Remove(limit))) { SessionStart = Run(TurnHookCommands.Touch(report)) };
        OwnerOnly.WriteAtomically(path, [.. AwJson.Serialize(new ClaudeSettingsDocument(Permissions: null, hooks), _json), .. "\n"u8]);
        return path;
    }

    /// <summary>Where the launch's settings file lives under <paramref name="directory"/>.</summary>
    /// <param name="directory">The launcher's policy directory.</param>
    /// <param name="launch">The launch.</param>
    /// <returns>The file's path.</returns>
    internal static string PathFor(string directory, LaunchId launch) => Path.Combine(directory, launch.Value + ".settings.json");

    /// <summary>Writes the file 0600 (the directory 0700) through a temp file and a rename.</summary>
    /// <param name="directory">The launcher's policy directory.</param>
    /// <param name="launch">The launch.</param>
    /// <param name="policy">The Step's policy.</param>
    /// <param name="sandbox">The sandbox plan's contribution, or null for an unconfined launch.</param>
    /// <returns>The file's path.</returns>
    internal static string Write(string directory, LaunchId launch, StepPolicy policy, SandboxPolicyOverlay? sandbox = null)
    {
        OwnerOnly.EnsureDirectory(directory);
        var path = PathFor(directory, launch);
        OwnerOnly.WriteAtomically(path, Render(policy, sandbox));
        return path;
    }

    /// <summary>Deletes the launch's file; a missing one is fine.</summary>
    /// <param name="directory">The launcher's policy directory.</param>
    /// <param name="launch">The launch.</param>
    internal static void Delete(string directory, LaunchId launch) => _ = OwnerOnly.TryDelete(PathFor(directory, launch));

    /// <summary>The note that stays when the settings file moved into a sandbox: the session still runs the turn hooks (issue 6030).</summary>
    internal static string HooksNoteFor(string directory, LaunchId launch) => Path.Combine(directory, launch.Value + ".turn-hooks");

    internal static void NoteHooks(string directory, LaunchId launch)
    {
        _ = Directory.CreateDirectory(directory);
        File.Create(HooksNoteFor(directory, launch)).Dispose();
    }

    internal static string StartNoteFor(string directory, LaunchId launch) => Path.Combine(directory, launch.Value + ".start-hook");

    /// <summary>Notes that the launch's agent got a session-start hook, so nothing is typed into it before it reports.</summary>
    internal static void NoteStartHook(string directory, LaunchId launch)
    {
        _ = Directory.CreateDirectory(directory);
        File.Create(StartNoteFor(directory, launch)).Dispose();
    }

    /// <summary>True when <see cref="NoteStartHook"/> was said for the launch.</summary>
    internal static bool AwaitsStart(string directory, LaunchId launch) => File.Exists(StartNoteFor(directory, launch));

    /// <summary>Writes the settings file of a person's resumed session: the turn hooks alone and no permission rule.</summary>
    internal static string WritePersons(string directory, LaunchId launch)
    {
        OwnerOnly.EnsureDirectory(directory);
        var path = PathFor(directory, launch);
        var hooks = TurnHooks(markers: false, column: true) with { SessionStart = ResumedThenStarted };
        OwnerOnly.WriteAtomically(path, [.. AwJson.Serialize(new ClaudeSettingsDocument(Permissions: null, hooks), _json), .. "\n"u8]);
        return path;
    }

    /// <summary>True when the launch's session tells Sindri when its turn ends.</summary>
    internal static bool Hooked(string directory, LaunchId launch) => File.Exists(PathFor(directory, launch)) || File.Exists(HooksNoteFor(directory, launch));
}
