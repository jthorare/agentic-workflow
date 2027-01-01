namespace Aw.Sindri.Ui.Phone.Mate;

/// <summary>One text of the standing instructions: what the computer holds, and what is typed here.</summary>
internal sealed class InstructionsText
{
    /// <summary>Gets a value indicating whether the computer's text was read.</summary>
    internal bool IsRead { get; private set; }

    /// <summary>Gets what the computer holds.</summary>
    internal string Saved { get; private set; } = string.Empty;

    /// <summary>Gets the mark of that text, or null from a computer that gives none.</summary>
    internal string? Sha256 { get; private set; }

    /// <summary>Gets or sets what is typed.</summary>
    internal string Draft { get; set; } = string.Empty;

    /// <summary>Gets a value indicating whether the typed text differs from the computer's.</summary>
    internal bool IsDirty => IsRead && !string.Equals(Draft.Trim(), Saved, StringComparison.Ordinal);

    /// <summary>Takes what the computer holds. Text typed here stays.</summary>
    /// <param name="saved">The computer's text.</param>
    /// <param name="sha256">Its mark, or null.</param>
    internal void Take(string saved, string? sha256)
    {
        var dirty = IsDirty;
        (Saved, Sha256, IsRead) = (saved, sha256, true);
        if (!dirty)
        {
            Draft = saved;
        }
    }

    /// <summary>Goes back to the computer's text.</summary>
    internal void Discard() => Draft = Saved;
}
