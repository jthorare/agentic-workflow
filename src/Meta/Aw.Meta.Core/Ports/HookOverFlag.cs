namespace Aw.Meta.Core.Ports;

/// <summary>One over-budget flag file: meta/hook-costs/over/&lt;session&gt;.&lt;hook&gt;.</summary>
/// <param name="Session">The session.</param>
/// <param name="Hook">The hook.</param>
/// <param name="Text">The file's text: one "key value limit" line per budget the hook is over.</param>
public sealed record HookOverFlag(string Session, string Hook, string Text);
