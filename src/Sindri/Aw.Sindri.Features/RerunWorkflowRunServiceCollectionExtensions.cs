using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.RerunWorkflowRun;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aw.Sindri.Features;

/// <summary>Registers the re-run from a step slice ('sindri wf rerun', #3204): behind the command chain; the service checks the run, the step and the input. Also the re-runs an answer asks for (#6370).</summary>
internal static class RerunWorkflowRunServiceCollectionExtensions
{
    internal static IServiceCollection AddRerunWorkflowRun(this IServiceCollection services)
    {
        services.TryAddSingleton<CommandGateLock>();
        services.TryAddSingleton<ICommandGate, CommandGateAccess>();
        return services
            .AddScoped<RerunContinuation>()
            .AddScoped<IValidator<RerunWorkflowRunRequest>, AcceptAllValidator<RerunWorkflowRunRequest>>()
            .AddCommand<RerunWorkflowRunRequest, RerunWorkflowRunResponse, RerunWorkflowRunService>()
            .AddScoped<AnswerRerunQuestions>().AddScoped<AnswerRerunStarter>().AddSingleton<AnswerRerunPass>().AddScoped<AnswerReruns>()
            .AddSingleton<IAnswerReruns>(static sp => new ScopedAnswerReruns((run, ct) => StartScoped(sp, run, ct), ct => StartEndedScoped(sp, ct)));
    }

    private static async ValueTask<Result<bool>> StartScoped(IServiceProvider provider, WorkflowRunId run, CancellationToken cancellationToken)
    {
        var scope = provider.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            return await scope.ServiceProvider.GetRequiredService<AnswerReruns>().Start(run, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async ValueTask<Result<int>> StartEndedScoped(IServiceProvider provider, CancellationToken cancellationToken)
    {
        var scope = provider.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            return await scope.ServiceProvider.GetRequiredService<AnswerReruns>().StartEnded(cancellationToken).ConfigureAwait(false);
        }
    }
}
