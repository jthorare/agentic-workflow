using System.Threading.Channels;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>Terminal sockets a test drives: each connect takes the next link, and everything the app sends is kept.</summary>
internal sealed class FakeTerminals : ITerminalConnector
{
    internal const string Frame = """{"t":"frame","seq":1,"rows":["hello from the mac"],"cursor":{"x":0,"y":0},"w":40,"h":3,"inMode":0,"alt":0,"dead":0}""";

    private readonly Queue<FakeLink?> _next = new();

    internal List<TerminalOpen> Opened { get; } = [];

    internal List<string> Sent { get; } = [];

    /// <summary>Told of each dial before it is answered.</summary>
    internal Action<TerminalOpen>? Dialled { get; set; }

    internal FakeLink Add(int? closeCode = null)
    {
        var link = new FakeLink(this, closeCode);
        _next.Enqueue(link);
        return link;
    }

    /// <summary>The next dial finds nothing that listens.</summary>
    internal void AddNothing() => _next.Enqueue(item: null);

    public Task<ITerminalLink?> Connect(TerminalOpen open, CancellationToken cancellationToken)
    {
        Opened.Add(open);
        Dialled?.Invoke(open);
        return Task.FromResult<ITerminalLink?>(_next.Count > 0 ? _next.Dequeue() : null);
    }

    internal sealed class FakeLink : ITerminalLink
    {
        private readonly Channel<string> _messages = Channel.CreateUnbounded<string>();
        private readonly FakeTerminals _owner;

        internal FakeLink(FakeTerminals owner, int? closeCode)
        {
            (_owner, CloseCode) = (owner, closeCode);
            if (closeCode is not null)
            {
                _ = _messages.Writer.TryComplete();
            }
        }

        public int? CloseCode { get; private set; }

        internal bool Disposed { get; private set; }

        /// <summary>Gets or sets a value indicating whether a send fails, as on a socket that is no longer open.</summary>
        internal bool Refuses { get; set; }

        /// <summary>Gets or sets a value indicating whether a send is canceled, as one in flight when the socket is aborted.</summary>
        internal bool Aborts { get; set; }

        internal void Say(string message) => _ = _messages.Writer.TryWrite(message);

        /// <summary>The computer closes the socket with a code, after what it has said.</summary>
        internal void Close(int code)
        {
            CloseCode = code;
            _ = _messages.Writer.TryComplete();
        }

        internal void Break() => _ = _messages.Writer.TryComplete(new IOException("the socket broke"));

        public async IAsyncEnumerable<TerminalServerMessage> Read([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await foreach (var message in _messages.Reader.ReadAllAsync(cancellationToken))
            {
                yield return TerminalSocketMessages.Parse(message);
            }
        }

        public Task<bool> Send(string json, CancellationToken cancellationToken)
        {
            if (Aborts)
            {
                return Task.FromException<bool>(new OperationCanceledException("the socket was aborted"));
            }

            if (!Refuses)
            {
                _owner.Sent.Add(json);
            }

            return Task.FromResult(!Refuses);
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }
}
