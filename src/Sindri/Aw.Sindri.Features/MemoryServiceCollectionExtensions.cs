using Aw.Kernel.Services;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Memory;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.CreateMemory;
using Aw.Sindri.Features.ExpireMemory;
using Aw.Sindri.Features.ForgetMemoryFact;
using Aw.Sindri.Features.ListMemories;
using Aw.Sindri.Features.SearchMemory;
using Aw.Sindri.Features.WriteMemoryFact;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>Registers the memory slices (agent-first PR 13).</summary>
internal static class MemoryServiceCollectionExtensions
{
    /// <summary>Adds CreateMemory, WriteMemoryFact and ForgetMemoryFact as commands behind the command chain (catalog rows allow agent sessions), ListMemories and SearchMemory behind the query chain, and the 'memory-expire' built-in service.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddMemorySlices(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services
            .AddScoped<MemoryEvents>()
            .AddScoped<WorkflowMemoryPort>()   // the memory blocks of a workflow reach the slices through it (agent-first PR 13 follow-up)
            .AddSingleton<IGraphMemoryPort>(static sp => new ScopedMemoryPort(
                async (request, ct) =>
                {
                    var scope = sp.CreateAsyncScope();   // why: the engine's blocks are singletons, the memory handlers are scoped
                    await using (scope.ConfigureAwait(false))
                    {
                        return await scope.ServiceProvider.GetRequiredService<WorkflowMemoryPort>().Recall(request, ct).ConfigureAwait(false);
                    }
                },
                async (request, ct) =>
                {
                    var scope = sp.CreateAsyncScope();
                    await using (scope.ConfigureAwait(false))
                    {
                        return await scope.ServiceProvider.GetRequiredService<WorkflowMemoryPort>().Remember(request, ct).ConfigureAwait(false);
                    }
                },
                async (request, ct) =>
                {
                    var scope = sp.CreateAsyncScope();
                    await using (scope.ConfigureAwait(false))
                    {
                        return await scope.ServiceProvider.GetRequiredService<WorkflowMemoryPort>().Forget(request, ct).ConfigureAwait(false);
                    }
                }))
            .AddScoped<IValidator<CreateMemoryRequest>, AcceptAllValidator<CreateMemoryRequest>>()
            .AddCommand<CreateMemoryRequest, CreateMemoryResponse, CreateMemoryService>()
            .AddScoped<IValidator<WriteMemoryFactRequest>, AcceptAllValidator<WriteMemoryFactRequest>>()
            .AddCommand<WriteMemoryFactRequest, WriteMemoryFactResponse, WriteMemoryFactService>()
            .AddScoped<IValidator<ForgetMemoryFactRequest>, AcceptAllValidator<ForgetMemoryFactRequest>>()
            .AddCommand<ForgetMemoryFactRequest, ForgetMemoryFactResponse, ForgetMemoryFactService>()
            .AddScoped<IValidator<ListMemoriesRequest>, AcceptAllValidator<ListMemoriesRequest>>()
            .AddQuery<ListMemoriesRequest, ListMemoriesResponse, ListMemoriesService>()
            .AddScoped<IValidator<SearchMemoryRequest>, AcceptAllValidator<SearchMemoryRequest>>()
            .AddQuery<SearchMemoryRequest, SearchMemoryResponse, SearchMemoryService>()
            .AddScoped<IScheduledService, ExpireMemoryService>()
            .AddSingleton(ExpireMemoryService.BuiltIn);   // runs without a profile entry, so PauseService refuses it
    }
}
