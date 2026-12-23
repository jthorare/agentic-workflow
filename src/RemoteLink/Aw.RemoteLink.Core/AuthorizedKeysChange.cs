namespace Aw.RemoteLink.Core;

/// <summary>The result of an edit: the whole new text and what happened.</summary>
/// <param name="Text">The file text after the edit; equal to the text before when nothing changed.</param>
/// <param name="Outcome">What the edit did.</param>
public sealed record AuthorizedKeysChange(string Text, AuthorizedKeysOutcome Outcome)
{
    /// <summary>Gets a value indicating whether the text differs from the text before.</summary>
    public bool Changed => Outcome is AuthorizedKeysOutcome.Added or AuthorizedKeysOutcome.Removed;
}
