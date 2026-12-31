using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Memory;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.ForgetMemoryFact;

/// <summary>Deletes facts by key, by tag or the expired ones. No selector or more than one is SND-MEM-003's sibling, a plain invalid input; an unknown memory is SND-MEM-001.</summary>
/// <param name="store">The memories.</param>
/// <param name="time">The clock, for 'expired'.</param>
/// <param name="events">Records who forgot the facts (#2460).</param>
/// <param name="callers">Who is forgetting; the reserved memories refuse a service and workflow/column memories allow only the owner or a workflow.</param>
/// <param name="views">The views reader used to check whether a memory is configured on a board column rule.</param>
internal sealed class ForgetMemoryFactService(
    IMemoryStore store, TimeProvider time, MemoryEvents events, ICallerContextAccessor callers, IViewReader views)
    : IService<ForgetMemoryFactRequest, ForgetMemoryFactResponse>
{
    private readonly IMemoryStore _store = store;
    private readonly TimeProvider _time = time;
    private readonly MemoryEvents _events = events;
    private readonly ICallerContextAccessor _callers = callers;
    private readonly IViewReader _views = views;

    public async ValueTask<Result<ForgetMemoryFactResponse>> Handle(ForgetMemoryFactRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var name = MemoryName.Parse(request.Name);
        if (name.IsError)
        {
            return name.Error;
        }

        if (await ColumnMemoryPolicy.Refusal(_callers, name.Value, _views, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        var chosen = new[] { !string.IsNullOrWhiteSpace(request.Fact), !string.IsNullOrWhiteSpace(request.Tag), request.Expired }.Count(static c => c);
        if (chosen != 1)
        {
            return SindriErrors.InvalidInput.With("Forget needs exactly one of a fact id, a tag or expired.");
        }

        var selector = request.Expired ? FactSelector.Expired(_time.GetUtcNow())
            : !string.IsNullOrWhiteSpace(request.Fact) ? FactSelector.ByKey(request.Fact)
            : FactSelector.ByTag(request.Tag!.Trim().ToLowerInvariant());   // why: exactly one selector was chosen and it is neither the fact nor expired, so the tag is set
        var deleted = await _store.Delete(name.Value, selector, cancellationToken).ConfigureAwait(false);
        if (deleted.IsError)
        {
            return deleted.Error;
        }

        if (deleted.Value > 0)
        {
            await _events.Forgotten(name.Value, request.Expired ? "expired" : !string.IsNullOrWhiteSpace(request.Fact) ? "fact" : "tag", deleted.Value, cancellationToken).ConfigureAwait(false);
        }

        return new ForgetMemoryFactResponse(deleted.Value);
    }
}
