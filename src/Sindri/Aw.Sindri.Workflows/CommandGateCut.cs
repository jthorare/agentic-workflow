using Aw.Sindri.Core.Graph;
using Temporalio.Exceptions;

namespace Aw.Sindri.Infrastructure.Workflows;

internal static class CommandGateCut
{
    internal static bool Applies(GraphNode node, ActivityFailureException failure) => false;

    internal static GraphBlockOutcome Outcome() => throw new NotSupportedException();
}
