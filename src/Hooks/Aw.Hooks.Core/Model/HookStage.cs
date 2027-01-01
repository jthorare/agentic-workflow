namespace Aw.Hooks.Core.Model;

/// <summary>Deterministic execution stage for in-process hook handlers.</summary>
public enum HookStage
{
    /// <summary>Side-effect recorders (fleet state, turn origin, teammate names).</summary>
    SideEffect = 0,

    /// <summary>Deterministic safety guards with sticky deny semantics.</summary>
    Safety = 1,

    /// <summary>Advisory and context-injecting hooks.</summary>
    Advisory = 2,

    /// <summary>Input rewriters (e.g. rtk-rewrite), never overriding a sticky deny.</summary>
    Rewrite = 3,
}
