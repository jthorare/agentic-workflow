namespace Aw.Sindri.Contracts.Jobs;

/// <summary>What GET /sindri/jobs is asked for; every part optional. The Jobs page filters in the app over one unfiltered read, so it sends none.</summary>
/// <param name="State">Only jobs in this state.</param>
/// <param name="Kind">Only jobs of this kind.</param>
public sealed record JobQuery(string? State = null, string? Kind = null);
