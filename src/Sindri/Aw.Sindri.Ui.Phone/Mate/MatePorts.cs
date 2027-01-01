using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Mate;

/// <summary>What the Mate's sheet and the questions to the Mate need of their computer and their phone.</summary>
/// <param name="Computer">The computer's name.</param>
/// <param name="Gate">The check that the owner holds the phone.</param>
/// <param name="Clock">The clock.</param>
internal sealed record MatePorts(string Computer, BiometricGate Gate, TimeProvider Clock)
{
    /// <summary>Gets what reads the agents and models to pick from.</summary>
    internal required Func<CancellationToken, Task<Result<AgentChoicesView>>> Choices { get; init; }

    /// <summary>Gets what reads the boards that can have instructions of their own.</summary>
    internal required Func<CancellationToken, Task<Result<BoardsView>>> Boards { get; init; }

    /// <summary>Gets what reads the standing instructions, with those of a board when one is named.</summary>
    internal required Func<string?, CancellationToken, Task<Result<StandingInstructionsView>>> ReadInstructions { get; init; }

    /// <summary>Gets what saves one text of them.</summary>
    internal required Func<SetStandingInstructionsBody, CancellationToken, Task<Result<SetStandingInstructionsResult>>> SaveInstructions { get; init; }

    /// <summary>Gets what reads the questions that wait for the Mate.</summary>
    internal required Func<CancellationToken, Task<Result<MateAskView[]>>> Asks { get; init; }

    /// <summary>Gets what answers one of them.</summary>
    internal required Func<string, AnswerMateAskBody, CancellationToken, Task<Result<MateAskView>>> Answer { get; init; }

    /// <summary>Gets what words an error of a computer whose Sindri is too old, or gives null.</summary>
    internal Func<Error, string, string?> Mismatch { get; init; } = static (_, _) => null;

    /// <summary>The ports of one computer.</summary>
    /// <param name="context">What its tabs are made from.</param>
    /// <returns>The ports.</returns>
    internal static MatePorts For(PhoneTabContext context) => new(context.Computer.Name, context.BiometricGate, context.Clock)
    {
        Choices = token => context.Api.AgentChoices(context.Address(), token),
        Boards = token => context.Api.ListBoards(context.Address(), token),
        ReadInstructions = (board, token) => context.Api.GetStandingInstructions(context.Address(), board, token),
        SaveInstructions = (body, token) => context.Api.SetStandingInstructions(context.Address(), body, token),
        Asks = token => context.Api.ListMateAsks(context.Address(), token),
        Answer = (id, body, token) => context.Api.AnswerMateAsk(context.Address(), id, body, token),
        Mismatch = MismatchOf(context),
    };

    /// <summary>What tells a route that an older Sindri doesn't have from every other error.</summary>
    /// <param name="context">What the computer's tabs are made from.</param>
    /// <returns>The words, or null for another error.</returns>
    internal static Func<Error, string, string?> MismatchOf(PhoneTabContext context) => (error, feature) =>
        context.FeatureMismatch(error.IsNotFound() ? System.Net.HttpStatusCode.NotFound : null, error.Code, feature);
}
