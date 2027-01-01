using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>A computer with nothing in the Mate's sheet and no question for it. A test replaces the calls it is about.</summary>
internal static class SampleMatePorts
{
    internal static MatePorts Of(TimeProvider clock, FakeAppLock? owner = null) => new("studio-mac", new BiometricGate(owner ?? new FakeAppLock { Name = "Touch ID" }), clock)
    {
        Choices = static _ => Answer(new AgentChoicesView([])),
        Boards = static _ => Answer(new BoardsView([])),
        ReadInstructions = static (_, _) => Answer(new StandingInstructionsView(string.Empty, string.Empty)),
        SaveInstructions = static (body, _) => Answer(new SetStandingInstructionsResult(body.Board, body.Text.Length)),
        Asks = static _ => Answer(Array.Empty<MateAskView>()),
        Answer = static (_, _, _) => throw new NotSupportedException("No question is open."),
    };

    internal static Task<Result<T>> Answer<T>(T value) => Task.FromResult<Result<T>>(value);
}
