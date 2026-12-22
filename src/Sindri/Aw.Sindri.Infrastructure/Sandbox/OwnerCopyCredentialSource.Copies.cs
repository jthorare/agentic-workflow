using Aw.Kernel;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Credentials;

namespace Aw.Sindri.Infrastructure.Sandbox;

internal sealed partial class OwnerCopyCredentialSource
{
    private Result<PreparedLogin> CopyClaude(string directory)
    {
        OwnerOnly.EnsureDirectory(Path.GetDirectoryName(directory)!);   // why: the copy directory always has a parent
        OwnerOnly.EnsureDirectory(directory);
        Stamp(directory);   // first: a sweep that meets the copy mid-Prepare sees it as new
        if (ClaudeLogin() is not { } login)
        {
            throw new IOException("no Claude Code login");   // why: Probe saw one a moment ago; Prepare turns this into the no-login refusal
        }

        OwnerOnly.WriteAtomically(directory + "/.credentials.json", login);
        if (File.Exists(_options.Home + "/.claude.json") && LoginFiles.WithoutMcpSecrets(File.ReadAllBytes(_options.Home + "/.claude.json")) is { } settings)
        {
            OwnerOnly.WriteAtomically(directory + "/.claude.json", settings);   // the owner's MCP servers keep their names, not the tokens they were given
        }

        SessionHookFiles.Write(_claudeHome, directory, SessionHookFiles.ClaudeFile);   // #4650: a copy without the hooks the plan drops, never the owner's own file

        var config = _options.Home + "/.claude-run";
        List<LoginMount> mounts = [new(_claudeHome, _claudeHome, MountMode.ReadOnly), new(directory, config, MountMode.ReadWrite)];
        mounts.AddRange(SessionHookFiles.Except(ReadOnlyEntries(_claudeHome, config, _claudeScratch), config, SessionHookFiles.ClaudeFile));
        return Prepared(mounts, "CLAUDE_CONFIG_DIR", config, directory);
    }

    private Result<PreparedLogin> CopyCodex(string directory)
    {
        OwnerOnly.EnsureDirectory(Path.GetDirectoryName(directory)!);   // why: the copy directory always has a parent
        OwnerOnly.EnsureDirectory(directory);
        Stamp(directory);   // first: a sweep that meets the copy mid-Prepare sees it as new
        CopyFile(_codexHome + "/auth.json", directory + "/auth.json");
        SessionHookFiles.Write(_codexHome, directory, SessionHookFiles.CodexFile);   // #4712: Codex's user-level hooks, filtered like Claude Code's settings
        var config = _options.Home + "/.codex-run";
        List<LoginMount> mounts = [new(_codexHome, _codexHome, MountMode.ReadOnly), new(directory, config, MountMode.ReadWrite)];
        mounts.AddRange(SessionHookFiles.Except(ReadOnlyEntries(_codexHome, config, _codexScratch, excludeSqliteAndLocks: true), config, SessionHookFiles.CodexFile));
        if (Directory.Exists(_codexHome + "/sessions"))
        {
            mounts.Add(new LoginMount(_codexHome + "/sessions", config + "/sessions", MountMode.ReadWrite));   // Sindri's readers find Codex transcripts in the owner's sessions
        }

        return Prepared(mounts, "CODEX_HOME", config, directory);
    }
}
