namespace Aw.Context.Core.Graph;

/// <summary>
/// How the text of an anchor refusal (SND-CONTEXT-003, -037) is scrubbed on its way out (#3045, #4196): a choice's label and the prose detail, which echoes the caller's text.
/// The machine lists ('candidates', 'suggestedAnchors', a choice's key) stay as stored: a key is what the next ask anchors on.
/// Keys stay raw on purpose (#4674). Every success answer already carries the raw key of each node it shows, so a scrubbed list here would protect nothing.
/// A scrubbed key would also match no node on the next ask. Keeping a secret out of a key is the job of map import and extract (follow-up #4840).
/// <see cref="AnchorMatch.Resolve"/> takes it as a required argument, so no call site leaves the scrub out without saying so (<see cref="None"/>).
/// </summary>
/// <param name="label">The scrubber of a choice's label: one line, capped.</param>
/// <param name="detail">The scrubber of the detail: the whole line, never cut.</param>
public sealed class AnchorScrub(Func<string, string> label, Func<string, string> detail)
{
    /// <summary>No scrub: every text as stored. For a caller whose refusal never leaves the engine, and for tests that read raw labels.</summary>
    public static AnchorScrub None { get; } = new(static text => text, static text => text);

    /// <summary>A choice's label, scrubbed.</summary>
    /// <param name="text">The label as stored, on one line.</param>
    /// <returns>The label to write.</returns>
    public string Label(string text) => label(text);

    /// <summary>A refusal's detail, scrubbed.</summary>
    /// <param name="text">The detail as built.</param>
    /// <returns>The detail to write.</returns>
    public string Detail(string text) => detail(text);
}
