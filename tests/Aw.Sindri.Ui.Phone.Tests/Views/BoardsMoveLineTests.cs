using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

#pragma warning disable MA0136 // why: the raw strings are JSON, where a line end changes nothing

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>"Moving…" is on the screen beside the open card, at large text too, and is spoken once.</summary>
[Trait("Lane", "integration")]
public sealed class BoardsMoveLineTests
{
    private const double Largest = 53d / 17;

    [Theory]
    [InlineData(381, 678, 1)]
    [InlineData(381, 678, Largest)]
    [InlineData(866, 669, 1)]
    [InlineData(866, 669, Largest)]
    public Task It_shows_with_the_card_and_is_spoken_once(double width, double height, double text) => OnUi(text, async () =>
    {
        const string Row = """{"id":"brd_1","name":"Sprint","columns":["To Do","In Progress"],"autoMove":false}""";
        const string Card = """{"card":{"id":"card_1","column":"In Progress","title":"Retry the export","version":1}}""";
        var sindri = new CannedSindri();
        sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}}]}""");
        sindri.On("GET /sindri/boards/brd_1", $$$"""{"boards":null,"board":{"board":{{{Row}}},"cards":[{{{Card}}}],"prOnly":[],"leftBehind":0}}""");
        sindri.On("POST /sindri/board-cards/move", """{"card":{"id":"card_1","column":"To Do","title":"Retry the export","version":2}}""");
        using var http = new HttpClient(sindri);
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var tab = new BoardsViewModel(RemoteSindri.Client(http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock), static () => RemoteSindri.Address(5000), clock: clock);
        await tab.Load();
        tab.Panes.Pick("card_1");
        await tab.Reading;
        var view = new Panel { Children = { new BoardsView { DataContext = tab } } };
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        List<string> said = [];
        var marks = new SpokenMarks(view, new PhoneVoice((words, _) => said.Add(words), clock), static () => false);
        Look(marks);
        clock.Advance(TimeSpan.FromSeconds(2));

        var answer = sindri.Hold("POST /sindri/board-cards/move");
        var move = tab.Cards[0].Moves[0].Open.Run();
        Look(marks);
        clock.Advance(TimeSpan.FromSeconds(6));   // past the time in which the same words are not said again anyway
        await tab.Load();
        Look(marks);

        var line = Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible && string.Equals(t.Text, CardLabels.Moving, StringComparison.Ordinal));
        var area = new Rect(line.TranslatePoint(default, window)!.Value, line.Bounds.Size);
        Assert.True(area.Left >= 0 && area.Right <= width + 0.5 && area.Top >= 0 && area.Bottom <= height + 0.5, $"the line is at {area}");
        Assert.Equal(1, said.Count(static w => string.Equals(w, CardLabels.Moving, StringComparison.Ordinal)));
        answer.SetResult();
        await move;
        window.Close();
    });

    private static void Look(SpokenMarks marks)
    {
        Dispatcher.UIThread.RunJobs();
        marks.Look();
    }

    private static Task<bool> OnUi(double text, Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardsMoveLineTests).Assembly).Dispatch(
        async () =>
        {
            var resources = Application.Current!.Resources;
            PhoneTextScale.Apply(resources, text);
            try
            {
                await body();
            }
            finally
            {
                PhoneTextScale.Apply(resources, 1);
            }

            return true;
        },
        TestContext.Current.CancellationToken);
}
