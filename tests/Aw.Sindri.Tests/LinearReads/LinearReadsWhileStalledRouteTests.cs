using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Tests.ApiGoldens;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.LinearReads;

/// <summary>
/// The Linear list and the since-you-looked strip are plain queries (#5259): they read the context store, not the views, so a stalled projector doesn't
/// refuse them. The app therefore has no line of its own for a stall on the Work page's Linear view.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class LinearReadsWhileStalledRouteTests
{
    [Theory]
    [InlineData("/sindri/linear/issues")]
    [InlineData("/sindri/linear/since")]
    public async Task A_stalled_projector_does_not_refuse_the_read(string path)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct, ItemScenarios.ProfileYaml,
            extra: services => services.Replace(ServiceDescriptor.Singleton<ILinearSideFacts>(LinearReadScenarios.Facts("linear-since", "empty"))));
        await ViewScenarios.Approve(host, ct);
        await ItemScenarios.Stall(host, ct);
        Assert.True(host.App.Services.GetRequiredService<IProjectorStatus>().Current.Stalled);

        var answer = await host.Http.Ask(Get(path, ItemScenarios.Human(host)));

        Assert.Equal(HttpStatusCode.OK, answer.Status);
    }
}
