using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Mate;

/// <summary>Asks the home Mate one question from a card's agent, once, and waits for its answer (POST /sindri/mate/asks, issue 6109).</summary>
internal sealed record AskMateRequest(string Id, string Card, string Question, int? TimeoutSeconds = null) : ICommand<MateAskView>
{
    internal const int DefaultTimeoutSeconds = 120;
    internal const int MaxTimeoutSeconds = 600;
}
