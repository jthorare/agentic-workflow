namespace Aw.Hooks.Core.Model;

/// <summary>The four agent host providers supported by 'aw-hook'.</summary>
public enum ProviderKind
{
    /// <summary>Claude Code.</summary>
    Claude = 0,

    /// <summary>OpenAI Codex CLI.</summary>
    Codex = 1,

    /// <summary>Cursor Agent.</summary>
    Cursor = 2,

    /// <summary>Antigravity CLI ('agy').</summary>
    Antigravity = 3,
}
