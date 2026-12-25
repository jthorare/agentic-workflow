using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Mate;

/// <summary>Records the home Mate's or owner's answer to a card agent's question (POST /sindri/mate/asks/{id}/answer, issue 6109).</summary>
internal sealed record AnswerMateAskRequest(string Id, string Answer) : ICommand<MateAskView>;
