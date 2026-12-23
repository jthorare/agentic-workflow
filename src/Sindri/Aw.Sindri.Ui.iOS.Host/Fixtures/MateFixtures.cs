using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <summary>The Mate tab with a made-up session: the real terminal view over one made-up frame. Nothing is dialled.</summary>
internal static class MateFixtures
{
    private const string Frame = """{"t":"frame","seq":1,"rows":["> what is blocked right now?","","Two things wait on you:","  1. the push approval for acme/shop","  2. Claude usage (3 sessions)","",">"],"cursor":{"x":2,"y":6},"w":40,"h":7,"inMode":0,"alt":0,"dead":0}""";

    internal static PhoneMateViewModel Make(bool stopped)
    {
        var status = Task.FromResult<Result<MateStatusView>>(new MateStatusView(stopped ? "stopped" : "running", "snd-mate"));
        return new(_ => status, _ => status, _ => status, static target => new PhoneTerminal(new OneFrame(), static () => new Uri("http://127.0.0.1:7415"), target));
    }

    private sealed class OneFrame : ITerminalConnector, ITerminalLink
    {
        public int? CloseCode => null;

        public Task<ITerminalLink?> Connect(TerminalOpen open, CancellationToken cancellationToken) => Task.FromResult<ITerminalLink?>(this);

        public async IAsyncEnumerable<TerminalServerMessage> Read([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            yield return TerminalSocketMessages.Parse(Frame);
            await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(true);
        }

        public Task<bool> Send(string json, CancellationToken cancellationToken) => Task.FromResult(true);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
