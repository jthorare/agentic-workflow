using System.Diagnostics;
using System.Globalization;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>One client of a hub: its process, what reads it and which server it is on (<see cref="TmuxControlHub"/>, continued).</summary>
internal sealed partial class TmuxControlHub
{
    // Asked once, of the client itself: it keeps its server while it lives. 0 (no clear answer) matches no pane's server.
    private static async Task<int> ServerOf(TmuxControlClient client, TerminalTarget viewed)
    {
        if (TmuxControlLine.From(viewed.Foreign ? TmuxList.Foreign : TmuxList.Launch, ["display-message", "-p", "-t", viewed.Pane, "#{pid}"]) is not { } line)
        {
            return 0;
        }

        var answer = await client.Run([line], CancellationToken.None).ConfigureAwait(false);
        return answer is { Ok: true, Replies: [{ Lines: [var text] }] } && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var pid) ? pid : 0;
    }

    /// <summary>One client process and what reads it.</summary>
    internal sealed class Attachment(Process process, TmuxControlClient client)
    {
        public TmuxControlClient Client { get; } = client;

        public Task<bool> Attached { get; set; } = Task.FromResult(false);

        /// <summary>Gets or sets the pid of the server the client attached to; 0 when it did not say.</summary>
        public int ServerPid { get; set; }

        /// <summary>Gets or sets when tmux took the attach, or null while it has not.</summary>
        public long? UpAt { get; set; }

        /// <summary>Gets or sets when the client was gone, or null while it lives.</summary>
        public long? LostAt { get; set; }

        /// <summary>Gets a value indicating whether tmux took the attach.</summary>
        public bool Up => UpAt is not null;

        public void End() => Kill(process);
    }
}
