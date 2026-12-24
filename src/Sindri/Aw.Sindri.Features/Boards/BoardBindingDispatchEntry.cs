namespace Aw.Sindri.Features.Boards;

/// <summary>Outcome of one binding evaluation during dispatch (issue 5248).</summary>
internal sealed record BoardBindingDispatchEntry(
    string BindingId,
    bool Dispatched,
    bool Deduplicated,
    string? Code = null,
    string? Reason = null,
    string? RunId = null);
