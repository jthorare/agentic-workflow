namespace Aw.Hooks.Core.Model;

/// <summary>Outcome of a hook handler or bridged script.</summary>
public enum HookVerdict
{
    /// <summary>No objection; allow the host action to proceed.</summary>
    Allow = 0,

    /// <summary>Block or deny the host action.</summary>
    Deny = 1,

    /// <summary>Prompt the user for confirmation.</summary>
    Ask = 2,
}
