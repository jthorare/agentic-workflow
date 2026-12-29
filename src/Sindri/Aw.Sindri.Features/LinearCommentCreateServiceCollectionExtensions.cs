using Aw.Kernel.Services;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.LinearIssues;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>Registers the Linear hub's comment and create writes (Linear hub spec §3, §5.2, §5.3; #2077 Ph3 1b) and the project writes.</summary>
internal static class LinearCommentCreateServiceCollectionExtensions
{
    /// <summary>Adds CommentLinearIssue and CreateLinearIssue behind the command chain.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddLinearCommentCreate(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services
            .AddScoped<LinearTeamGate>()
            .AddScoped<IValidator<CommentLinearIssueRequest>, AcceptAllValidator<CommentLinearIssueRequest>>().AddCommand<CommentLinearIssueRequest, CommentLinearIssueResponse, CommentLinearIssueService>()
            .AddScoped<IValidator<CreateLinearIssueRequest>, AcceptAllValidator<CreateLinearIssueRequest>>().AddCommand<CreateLinearIssueRequest, CreateLinearIssueResponse, CreateLinearIssueService>();
    }

    /// <summary>Adds CreateLinearProject, ChangeLinearProject and PostLinearProjectUpdate behind the command chain (boards spec D5, #4980), and the live read of a project behind the query chain (#5489).</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddLinearProjectWrites(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services
            .AddScoped<IValidator<CreateLinearProjectRequest>, AcceptAllValidator<CreateLinearProjectRequest>>().AddCommand<CreateLinearProjectRequest, CreateLinearProjectResponse, CreateLinearProjectService>()
            .AddScoped<IValidator<ChangeLinearProjectRequest>, AcceptAllValidator<ChangeLinearProjectRequest>>().AddCommand<ChangeLinearProjectRequest, LinearProjectChangeResult, ChangeLinearProjectService>()
            .AddScoped<IValidator<PostLinearProjectUpdateRequest>, AcceptAllValidator<PostLinearProjectUpdateRequest>>().AddCommand<PostLinearProjectUpdateRequest, PostLinearProjectUpdateResponse, PostLinearProjectUpdateService>()
            .AddScoped<IValidator<GetLiveLinearProjectRequest>, AcceptAllValidator<GetLiveLinearProjectRequest>>().AddQuery<GetLiveLinearProjectRequest, LinearProjectWriteView, GetLiveLinearProjectService>()
            .AddScoped<IValidator<ListLinearTeamProjectsRequest>, AcceptAllValidator<ListLinearTeamProjectsRequest>>().AddQuery<ListLinearTeamProjectsRequest, ListLinearTeamProjectsResponse, ListLinearTeamProjectsService>();
    }
}
