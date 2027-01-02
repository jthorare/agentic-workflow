namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>Cards rescued by hand, each counted once, and how many of them each reason touched.</summary>
/// <param name="Cards">The rescued cards.</param>
/// <param name="StartedAgain">Cards with a run a person started again or continued.</param>
/// <param name="Cancelled">Cards with a run a person cancelled.</param>
/// <param name="MovedBack">Cards a person moved back or reopened.</param>
/// <param name="HandsOff">Cards a person turned hands-off on for.</param>
/// <param name="TakenOver">Cards with a step a person took over.</param>
/// <param name="Named">The rescued cards by title; empty in the public form.</param>
public sealed record BoardRescues(
    int Cards,
    int StartedAgain,
    int Cancelled,
    int MovedBack,
    int HandsOff,
    int TakenOver,
    IReadOnlyList<BoardRescuedCard> Named);
