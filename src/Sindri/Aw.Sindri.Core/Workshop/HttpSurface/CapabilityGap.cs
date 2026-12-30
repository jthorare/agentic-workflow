namespace Aw.Sindri.Core.Workshop.HttpSurface;

/// <summary>One explicitly reported capability that is absent on a given surface archetype (never silently skipped).</summary>
/// <param name="Capability">Stable capability key (for example 'dom.xray' or 'browser.chaos').</param>
/// <param name="Reason">Plain-language explanation of why the capability is absent.</param>
public sealed record CapabilityGap(string Capability, string Reason);
