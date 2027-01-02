namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>What Claude Code's screen says about its vim keys.</summary>
internal enum PromptMode
{
    /// <summary>No mode is named: normal mode, a prompt without vim keys, or a setting that hides the name.</summary>
    Unnamed,

    /// <summary>Letters are text.</summary>
    Insert,

    /// <summary>Letters are commands on a selection.</summary>
    Visual,
}
