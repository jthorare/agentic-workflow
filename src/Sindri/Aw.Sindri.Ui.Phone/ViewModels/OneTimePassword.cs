using Aw.RemoteLink.Core;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// The computer's password between the form and the one call that uses it. Nothing else in the app holds it, and it is gone as soon as the key is on the
/// computer, the sign-in failed, or the person left.
/// </summary>
internal sealed class OneTimePassword
{
    /// <summary>Gets or sets who is told that the password changed or went.</summary>
    internal Action? Listener { get; set; }

    /// <summary>Gets a value indicating whether there is one.</summary>
    internal bool IsSet => Text.Length > 0;

    /// <summary>Gets or sets the text of the form's field.</summary>
    internal string Text
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                Listener?.Invoke();
            }
        }
    } = string.Empty;

    /// <summary>Gives the password for a call and keeps it: the first call may stop at the fingerprint question before it sends anything.</summary>
    /// <returns>The password, or null.</returns>
    internal LinkPassword? Peek() => IsSet ? new LinkPassword(Text) : null;

    /// <summary>Forgets it.</summary>
    internal void Clear() => Text = string.Empty;

    /// <inheritdoc />
    public override string ToString() => IsSet ? "OneTimePassword(set)" : "OneTimePassword(empty)";
}
