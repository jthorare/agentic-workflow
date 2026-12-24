namespace Aw.Context.Features.WriteLinear;

/// <summary>What a Linear write send came to: the record Linear has now, or none when nobody confirmed it.</summary>
/// <typeparam name="T">The Linear record view.</typeparam>
/// <param name="Record">The confirmed record, or null when the outcome is unknown.</param>
/// <param name="FoundOnReread">True when Linear's reply was missing or refused a repeated client id and a follow-up live read confirmed it.</param>
internal readonly record struct LinearWriteLanding<T>(T? Record, bool FoundOnReread)
    where T : class;
