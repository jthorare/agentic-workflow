using Aw.Kernel.Services;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.Search;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>The search slice's registration (issue 6088).</summary>
internal static class SearchServiceCollectionExtensions
{
    /// <summary>Adds Search behind the query chain; its facts are registered with the Reviews list and the Linear list.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddSearchQueries(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddScoped<ISearchedIssues, SearchedLinearIssues>().AddScoped<IValidator<SearchRequest>, AcceptAllValidator<SearchRequest>>().AddQuery<SearchRequest, SearchResponse, SearchService>();
    }
}
