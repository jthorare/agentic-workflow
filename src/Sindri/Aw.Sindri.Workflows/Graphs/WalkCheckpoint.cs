using Aw.Sindri.Infrastructure.Workflows.Activities;

namespace Aw.Sindri.Infrastructure.Workflows.Graphs;

internal sealed record WalkCheckpoint(AgentCheckpoint Agents, IReadOnlyList<GraphRestoredNode> Decided,
    long Tokens, long? Budget, IReadOnlyList<GraphAnswerInput> Answers, int Skipped = 0);
