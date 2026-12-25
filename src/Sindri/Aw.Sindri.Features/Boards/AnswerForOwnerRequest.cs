using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>A card's Mate passes on an answer that the owner typed to it.</summary>
/// <param name="Card">The card.</param>
/// <param name="Question">The open question's id.</param>
/// <param name="Choice">One of the question's choices.</param>
/// <param name="Words">The owner's sentence; it goes with the answer into the next step.</param>
public sealed record AnswerForOwnerRequest(string Card, string Question, string Choice, string Words) : ICommand<AnswerForOwnerResponse>;
