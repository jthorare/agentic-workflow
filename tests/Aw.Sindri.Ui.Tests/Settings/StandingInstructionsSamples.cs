using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Instructions;

namespace Aw.Sindri.Ui.Tests.Settings;

internal static class StandingInstructionsSamples
{
    internal static readonly Uri Api = new("http://127.0.0.1:7410/");

    internal static ComposedBoardView Board(string id, string name, string? repo = null) =>
        new(new BoardRowView(id, name, ["To Do", "Done"], repo), [], [], 0, Github: null);

    internal static StandingInstructionsViewModel Card(FakeSindriApi server) => new(() => Api, server);
}
