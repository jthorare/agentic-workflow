using Aw.Kernel;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Host.Endpoints;

internal static class OutsideTextResults
{
    /// <summary>As <see cref="HttpResults.ToHttpResult{T}"/>, with a success fenced for a session and for fence=1.</summary>
    internal static IResult ToOutsideTextResult<T>(this Result<T> result, HttpContext http, OutsideText kind) =>
        !result.IsError && TodoEndpoints.Fenced(http.RequestServices.GetRequiredService<ICallerContextAccessor>(), http.Request.Query["fence"])
            ? http.RequestServices.GetRequiredService<IOutsideTextFencing>().Fenced(result.Value, kind)
            : result.ToHttpResult();
}
