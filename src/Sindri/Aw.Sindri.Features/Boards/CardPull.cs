using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>A pull request a card gets.</summary>
/// <param name="Pr">The pull request, 'owner/name#42'.</param>
/// <param name="Draft">Whether it is a draft.</param>
/// <param name="From">What found it.</param>
/// <param name="Run">The run that opened it, or null.</param>
internal sealed record CardPull(string Pr, bool Draft, string From, WorkflowRunId? Run = null);
