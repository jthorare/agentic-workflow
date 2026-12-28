using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Asks which shared boards this build carries.</summary>
public sealed record ListBoardDefinitionsRequest() : IQuery<ListBoardDefinitionsResponse>;
