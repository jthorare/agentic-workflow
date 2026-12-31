using Aw.Hooks.Core.Ids;
using Aw.Hooks.Core.Model;

namespace Aw.Hooks.Core.Ports;

/// <summary>Records per-call hook cost metrics under '$AW_STATE_DIR/hook-costs/&lt;sid&gt;.jsonl'.</summary>
public interface IHookCostRecorder
{
    /// <summary>Creates an 'AW_HOOK_CALL' correlation tag, or returns null when cost recording is disabled.</summary>
    /// <param name="sessionId">Validated session ID, or null.</param>
    /// <returns>The call correlation tag, or null.</returns>
    public string? CreateCallTag(SafeId? sessionId);

    /// <summary>Appends one cost record without ever throwing or modifying hook decisions.</summary>
    /// <param name="entry">The cost entry.</param>
    public void Record(HookCostEntry entry);
}
