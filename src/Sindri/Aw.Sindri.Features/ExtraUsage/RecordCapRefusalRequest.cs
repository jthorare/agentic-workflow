using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.ExtraUsage;

/// <summary>A launch's request did not fit the daily cap. The model proxy sends it; no route does.</summary>
/// <param name="Launch">The launch.</param>
/// <param name="NeededMicroUsd">The most the request can cost.</param>
public sealed record RecordCapRefusalRequest(LaunchId Launch, long NeededMicroUsd);
