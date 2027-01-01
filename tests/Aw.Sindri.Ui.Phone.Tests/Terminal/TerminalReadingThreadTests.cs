using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

/// <summary>A picture's rows are read on a worker thread, and the picture is handed over on the UI thread, in the order it came.</summary>
[Lane(TestLane.Unit)]
public sealed class TerminalReadingThreadTests
{
    [Fact]
    public void The_rows_are_read_off_the_UI_thread_and_the_pictures_are_told_on_it() => UiPump.Run(async () =>
    {
        var ui = Environment.CurrentManagedThreadId;
        var link = new Link(pictures: 20);
        var (told, rows) = (new List<int>(), new List<string>());
        var events = new LiveEvents(
            (grid, _) =>
            {
                told.Add(Environment.CurrentManagedThreadId);
                rows.Add(grid.RowText(0).TrimEnd());
            },
            static (_, _) => { },
            static () => { },
            static _ => { },
            TimeProvider.System);

        var end = await LiveStream.Run(link, static () => new TerminalOpen(RemoteSindri.Address(5000), "claude-code", "s1", 200, 200), events, drawnBefore: false, TestContext.Current.CancellationToken);

        Assert.Equal(LiveEnd.Gone, end);
        Assert.Equal(Enumerable.Range(1, 20).Select(static i => "row " + i.ToString(CultureInfo.InvariantCulture)), rows, StringComparer.Ordinal);
        Assert.All(told, t => Assert.Equal(ui, t));
        Assert.NotEmpty(link.ReadOn);
        Assert.DoesNotContain(ui, link.ReadOn);
    });

    // A computer whose pictures are all there at once, as after a stall: nothing waits between them, so only the app decides who reads them.
    private sealed class Link(int pictures) : ITerminalConnector, ITerminalLink
    {
        internal ConcurrentQueue<int> ReadOn { get; } = new();

        public int? CloseCode => 4016;

        public Task<ITerminalLink?> Connect(TerminalOpen open, CancellationToken cancellationToken) => Task.FromResult<ITerminalLink?>(this);

        public async IAsyncEnumerable<TerminalServerMessage> Read([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.CompletedTask;
            for (var i = 1; i <= pictures; i++)
            {
                yield return new TerminalServerMessage(TerminalServerKind.Frame, new Rows("row " + i.ToString(CultureInfo.InvariantCulture), ReadOn), TerminalStatus.Parse("0 0 10 1 0 0 0"), i);
            }
        }

        public Task<bool> Send(string json, CancellationToken cancellationToken) => Task.FromResult(true);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class Rows(string row, ConcurrentQueue<int> readOn) : IReadOnlyList<string>
    {
        public int Count => 1;

        public string this[int index] => Read();

        public IEnumerator<string> GetEnumerator()
        {
            yield return Read();
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        private string Read()
        {
            readOn.Enqueue(Environment.CurrentManagedThreadId);
            return row;
        }
    }
}
