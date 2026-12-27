#pragma warning disable CA1822, IDE0060, MA0182 // why: a stub for the red run
using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.Phone.Mate;

/// <content>Reads back to the start of the conversation (issue 6039).</content>
internal sealed partial class MateChat
{
    /// <summary>Gets what reads the messages before a place; null leaves older messages to the computer.</summary>
    internal Func<long, string, CancellationToken, Task<Result<MateMessagesView>>>? ReadOlder { get; init; }

    /// <summary>Gets the line above the first message when older ones can't be shown, or null.</summary>
    public string? Start { get; private set => Set(ref field, value); }

    /// <summary>Gets what reading older messages says while it takes long or after it failed, or null.</summary>
    public string? OlderNote { get; private set => Set(ref field, value); }

    /// <summary>Reads the page before the oldest message, if there is one to read now.</summary>
    /// <returns>When the answer is in.</returns>
    internal Task LoadOlder() => Task.CompletedTask;

    /// <summary>A person scrolled again, so a read that failed is tried once more.</summary>
    internal void AllowOlder()
    {
    }
}
