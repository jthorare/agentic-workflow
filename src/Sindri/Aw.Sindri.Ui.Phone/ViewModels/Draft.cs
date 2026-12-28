using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What is typed for a workflow's question. Text typed for a question that has changed since is kept, and isn't sent until the person edits it.</summary>
internal sealed class Draft : ObservableObject
{
    /// <summary>Gets or sets the typed text.</summary>
    public string Text
    {
        get;
        set
        {
            if (!string.Equals(field, value, StringComparison.Ordinal))
            {
                Set(ref field, value);
                Flag(changed: false);
            }
        }
    } = string.Empty;

    /// <summary>Gets a value indicating whether the question changed since it was typed.</summary>
    public bool Changed { get; private set; }

    /// <summary>Gets or sets what is told when <see cref="Changed"/> turns.</summary>
    internal Action? Turned { get; set; }

    /// <summary>Gets the line that says so, or null.</summary>
    public string? Note => Changed ? PhoneLabels.QuestionChanged : null;

    /// <summary>Gets a value indicating whether it can be sent.</summary>
    public bool CanSend => !Changed && !string.IsNullOrWhiteSpace(Text);

    /// <summary>Takes over what was typed on the row's card before.</summary>
    /// <param name="before">That card's text.</param>
    /// <param name="sameQuestion">Whether both cards ask the same question.</param>
    internal void Take(Draft before, bool sameQuestion)
    {
        Text = before.Text;
        Flag(!string.IsNullOrWhiteSpace(Text) && (before.Changed || !sameQuestion));
    }

    /// <summary>Marks the text as typed for an older question, or not.</summary>
    /// <param name="changed">Whether the question changed since.</param>
    internal void Flag(bool changed)
    {
        var turned = Changed != changed;
        Changed = changed;
        OnChanged(nameof(Changed));
        OnChanged(nameof(Note));
        OnChanged(nameof(CanSend));
        if (turned)
        {
            Turned?.Invoke();
        }
    }
}
