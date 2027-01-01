using Temporalio.Workflows;

namespace Aw.Architecture.Tests.WorkflowFixtures;

/// <summary>Every way to write ConfigureAwait: the first group may leave the workflow scheduler, the second never does (an ARCH-WF-001 fixture read as IL, never run).</summary>
[Workflow]
internal static class ConfigureAwaitWorkflow
{
    internal static async Task Variable(Task work, bool flag) => await work.ConfigureAwait(flag);

    internal static async Task<int> VariableOfT(Task<int> work, bool flag) => await work.ConfigureAwait(flag);

    internal static async Task Branch(Task work, bool flag) => await work.ConfigureAwait(!flag || Environment.ProcessorCount > 1);

    internal static async Task ValueTaskFalse(ValueTask work) => await work.ConfigureAwait(false);

    internal static async Task DisposeFalse(IAsyncDisposable resource)
    {
        await using (resource.ConfigureAwait(false))
        {
        }
    }

    internal static async Task OptionsNone(Task work) => await work.ConfigureAwait(ConfigureAwaitOptions.None);

    internal static async Task OptionsSuppress(Task work) => await work.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

    internal static async Task OptionsVariable(Task work, ConfigureAwaitOptions options) => await work.ConfigureAwait(options);

    internal static async Task True(Task work) => await work.ConfigureAwait(true);

    internal static async Task OptionsCapture(Task work) => await work.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext);

    internal static async Task OptionsCaptureAndSuppress(Task work) =>
        await work.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);

    internal static bool NotAwaitable() => NotAwaitableFixture.ConfigureAwait(false);
}
