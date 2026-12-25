using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>One PR's review before GitHub has it (issue 3099): the text and how the last send ended. The text leaves it only when GitHub has it.</summary>
internal sealed partial class ReviewDraftViewModel : ObservableObject
{
    internal ReviewDraftViewModel(string key, ReviewDraftPrefs? stored = null)
    {
        Key = key;
        Body = stored?.Body ?? string.Empty;
        _tries.AddRange(stored?.Tries ?? []);
    }

    /// <summary>True when the stored draft of this PR could not be read: nothing is written over it.</summary>
    internal bool IsUnread { get; set; }

    /// <summary>"owner/name#N"; empty before a PR is shown.</summary>
    internal string Key { get; }

    /// <summary>True once a PR is shown.</summary>
    public bool IsBound => Key.Length > 0;

    /// <summary>The review's text.</summary>
    public string Body
    {
        get;
        set
        {
            if (string.Equals(field, value, StringComparison.Ordinal))
            {
                return;
            }

            Set(ref field, value ?? string.Empty);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    } = string.Empty;

    /// <summary>How the last send ended; empty before one.</summary>
    public string Outcome { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>"Sending…" while a send is on its way; empty otherwise.</summary>
    public string SendingText => IsSending ? Labels.ReviewSending : string.Empty;

    /// <summary>True while a send is on its way.</summary>
    internal bool IsSending
    {
        get;
        set
        {
            field = value;
            OnChanged(nameof(IsIdle));
            OnChanged(nameof(SendingText));
        }
    }

    /// <summary>True when the send buttons can be pressed.</summary>
    public bool IsIdle => IsBound && !IsSending;

    /// <summary>The text changed.</summary>
    internal event EventHandler? Changed;

    /// <summary>What a restart needs; null when there is nothing to keep.</summary>
    internal ReviewDraftPrefs? Stored() => Body.Length == 0 && _tries.Count == 0 ? null : new ReviewDraftPrefs(Body, _tries.Count == 0 ? null : [.. _tries]);

    /// <summary>The stored draft was read after all: its words go before the ones typed since.</summary>
    /// <returns>True when words came back.</returns>
    internal bool Recover(ReviewDraftPrefs? stored)
    {
        IsUnread = false;
        _tries.InsertRange(0, stored?.Tries ?? []);
        if (stored is { Body.Length: > 0 })
        {
            Body = Body.Length == 0 ? stored.Body : stored.Body + "\n" + Body;
            Outcome = Labels.ReviewReadBack;
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return stored is { Body.Length: > 0 };
    }
}
