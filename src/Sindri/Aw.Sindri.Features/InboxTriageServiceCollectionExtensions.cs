using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Triage;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.InboxTriage;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>Registers the inbox triage (Boards PR 7).</summary>
internal static class InboxTriageServiceCollectionExtensions
{
    /// <summary>Adds the 'triage_answer' port and the owner's reopen of a held question.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddInboxTriage(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services
            .AddSingleton<IInboxTriageDispatcher, InboxTriageDispatcher>()
            .AddSingleton<InboxTriageQueue>().AddSingleton<IInboxTriageScheduler>(static sp => sp.GetRequiredService<InboxTriageQueue>())
            .AddScoped<TriageAuthority>().AddScoped<TriageAnswerPort>()
            .AddSingleton<ITriageAnswerPort>(static sp => new ScopedTriageAnswerPort((run, answer, ct) => AnswerScoped(sp, run, answer, ct)))
            .AddScoped<IValidator<ReopenTriageRequest>, AcceptAllValidator<ReopenTriageRequest>>()
            .AddCommand<ReopenTriageRequest, ReopenTriageResponse, ReopenTriageService>();
    }

    private static async ValueTask<Result<TriageAnswered>> AnswerScoped(IServiceProvider provider, WorkflowRunId run, TriageAnswerAsk answer,
        CancellationToken cancellationToken)
    {
        var scope = provider.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            return await scope.ServiceProvider.GetRequiredService<TriageAnswerPort>().Answer(run, answer, cancellationToken).ConfigureAwait(false);
        }
    }
}
