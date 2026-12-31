using Aw.Kernel.Services;
using Aw.Sindri.Features.ApproveWorkshop;
using Aw.Sindri.Features.DraftWorkshop;
using Aw.Sindri.Features.GetWorkshop;
using Aw.Sindri.Features.GetWorkshopBootstrap;
using Aw.Sindri.Features.GetWorkshopRun;
using Aw.Sindri.Features.GetWorkshopXray;
using Aw.Sindri.Features.ListWorkshopRuns;
using Aw.Sindri.Features.StartWorkshop;
using Aw.Sindri.Features.StopWorkshop;
using Aw.Sindri.Features.WriteWorkshopDraft;
using Aw.Sindri.Host;
using Aw.Workshop.Core;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.Workshop;

public sealed class WorkshopHostWiringTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task All_workshop_endpoints_and_mcp_tools_resolve()
    {
        var home = Directory.CreateTempSubdirectory("workshop-di-");
        try
        {
            var services = Composition.Compose(new ServiceCollection(), key => key switch
            {
                "AW_SINDRI_HOME" or "AW_STATE_DIR" => home.FullName,
                _ => null,
            }, TimeProvider.System);
            await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
            await using var scope = provider.CreateAsyncScope();
            var scoped = scope.ServiceProvider;
            _ = scoped.GetRequiredService<WorkshopToolAuth>();
            _ = scoped.GetRequiredService<IService<GetWorkshopRequest, GetWorkshopResponse>>();
            _ = scoped.GetRequiredService<IService<ApproveWorkshopRequest, WorkshopApproval>>();
            _ = scoped.GetRequiredService<IService<ListWorkshopRunsRequest, ListWorkshopRunsResponse>>();
            _ = scoped.GetRequiredService<IService<GetWorkshopRunRequest, WorkshopRun>>();
            _ = scoped.GetRequiredService<IService<GetWorkshopXrayRequest, GetWorkshopXrayResponse>>();
            _ = scoped.GetRequiredService<IService<GetWorkshopBootstrapRequest, GetWorkshopBootstrapResponse>>();
            _ = scoped.GetRequiredService<IService<StartWorkshopRequest, WorkshopRun>>();
            _ = scoped.GetRequiredService<IService<StopWorkshopRequest, WorkshopRun>>();
            _ = scoped.GetRequiredService<IService<DraftWorkshopRequest, DraftWorkshopResponse>>();
            _ = scoped.GetRequiredService<IService<WriteWorkshopDraftRequest, WriteWorkshopDraftResponse>>();
        }
        finally
        {
            home.Delete(recursive: true);
        }
    }
}
