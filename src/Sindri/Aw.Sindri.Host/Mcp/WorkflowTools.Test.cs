using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Features.TestWorkflow;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

internal static partial class WorkflowTools
{
    // red stub: the fix builds workflow_test
    private static ValueTask<CallToolResult> CallTest(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        _ = (services, arguments, ct, typeof(TestWorkflowRequest));
        throw new NotSupportedException("workflow_test is not built yet");
    }
}
