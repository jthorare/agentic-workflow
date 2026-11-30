namespace Aw.Sindri.Core.Sandbox.Plan;

/// <summary>
/// Puts <see cref="HookTreatment.Drop"/> into effect (#4650): finds the hook commands in a Claude Code settings file that run a dropped hook,
/// so the settings a sandboxed session reads register none of them.
/// </summary>
public static class DroppedHooks
{
    /// <summary>
    /// Whether a settings hook command runs the hook: it holds the tag 'aw:&lt;hook&gt;' as a word, or a word whose file name is '&lt;hook&gt;.sh'.
    /// That covers the bare form, the form inside the cost wrapper ('hook-run.sh aw:&lt;hook&gt; &lt;script&gt;') and a hand-written entry with no tag.
    /// </summary>
    /// <param name="command">The command text of one settings hook entry.</param>
    /// <param name="hook">The hook's name, as <see cref="HookInventory"/> lists it.</param>
    /// <returns>True when the command names the hook.</returns>
    public static bool Names(string command, string hook) => throw new NotSupportedException();
}
