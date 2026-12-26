#pragma warning disable MA0182 // see TerminalViewViewModel.cs
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>The terminal view (continued): giving the agent a file (issue 6083).</summary>
internal sealed partial class TerminalViewViewModel
{
    /// <summary>The line over the pane while a file goes out, and why one didn't; empty otherwise.</summary>
    public string AttachLine { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Sends the files and types their paths into the terminal.</summary>
    /// <param name="files">The files, in order.</param>
    /// <param name="cancellationToken">Cancels the send.</param>
    /// <returns>When done.</returns>
    internal Task Attach(IReadOnlyList<TerminalFile> files, CancellationToken cancellationToken) => throw new NotSupportedException();
}
