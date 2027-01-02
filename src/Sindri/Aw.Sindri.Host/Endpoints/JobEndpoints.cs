using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Jobs;
using Microsoft.AspNetCore.Http.Features;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>Maps job-class commands (API P6): the generic route a lane adds with one line, next to its AddJob registration and its JobRows.Job catalog row.</summary>
internal static class JobEndpoints
{
    /// <summary>
    /// Maps <paramref name="route"/> (under /sindri) as a POST that binds <typeparamref name="TRequest"/> from the JSON body, calls its chained start
    /// service and answers <see cref="JobStartedResponse"/> (status and ProblemDetails as every command endpoint). A job whose request is built from route
    /// values maps its own endpoint instead, as RunService does.
    /// </summary>
    /// <param name="group">The commands group (Origin refused before binding).</param>
    /// <param name="route">The route, for example '/context/sources/sync'.</param>
    /// <param name="bind">Builds the request from the call when it is not the JSON body (RunService reads its '{name}' route value); null binds the body.</param>
    /// <param name="whenEmpty">The request a call with no body means (every field optional), or null when an empty body is refused.</param>
    /// <typeparam name="TRequest">The job request.</typeparam>
    /// <typeparam name="TResult">What the work returns.</typeparam>
    /// <returns>The same group.</returns>
    internal static RouteGroupBuilder MapJob<TRequest, TResult>(this RouteGroupBuilder group, string route, Func<HttpContext, Result<TRequest>>? bind = null, Func<TRequest>? whenEmpty = null)
        where TRequest : class, IJob<TResult>
    {
        ArgumentNullException.ThrowIfNull(group);
        var mapped = group.MapPost(route, async Task<IResult> (HttpContext http) =>
        {
            var json = http.RequestServices.GetRequiredService<JsonSerializerOptions>();
            TRequest? request = null;
            if (bind is not null)
            {
                var bound = bind(http);
                if (bound.IsError)
                {
                    return HttpResults.Problem(bound.Error);
                }

                request = bound.Value;
            }

            request ??= whenEmpty is not null && EmptyBody(http) ? whenEmpty() : null;

            try
            {
                request ??= await JsonSerializer.DeserializeAsync(http.Request.Body, (JsonTypeInfo<TRequest>)json.GetTypeInfo(typeof(TRequest)), http.RequestAborted).ConfigureAwait(false);
            }
            catch (JsonException e)
            {
                return HttpResults.Problem(SindriErrors.InvalidInput.With("the request body isn't valid: " + e.Message));
            }

            var service = http.RequestServices.GetRequiredService<IService<TRequest, JobStartedResponse>>();
            return request is null
                ? HttpResults.Problem(SindriErrors.InvalidInput.With("the request body is empty"))
                : (await service.Handle(request, http.RequestAborted).ConfigureAwait(false)).ToHttpResult();
        });
        _ = mapped.WithMetadata(new JobRouteMetadata(typeof(TRequest)));
        DescribeJob(mapped, route);
        return group;
    }

    private static void DescribeJob(RouteHandlerBuilder mapped, string route)
    {
        _ = route switch
        {
            "/setup/repos" => mapped.WithContract<Contracts.Setup.AddRepoRequest, Contracts.JobStarted>(),
            "/setup/mcp" => mapped.WithContract<Contracts.Setup.RegisterMcpRequest, Contracts.JobStarted>(),
            "/context/pins" => mapped.WithContract<Contracts.Context.PinConceptsBody, Contracts.JobStarted>(),
            "/context/pages" => mapped.WithContract<Contracts.Context.PagesSetBody, Contracts.JobStarted>(),
            _ => mapped.WithContract<Contracts.JobStarted>(),
        };
    }

    /// <summary>A call that sent no body (an explicit zero length, or a request the server knows can't have one).</summary>
    private static bool EmptyBody(HttpContext http) =>
        http.Request.ContentLength == 0 || http.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == false;
}
