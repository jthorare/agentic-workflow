namespace Aw.Sindri.Contracts.Reviews;

/// <summary>A library folder that could not be read.</summary>
/// <param name="Root">The folder.</param>
/// <param name="Reason">Why ("permission denied").</param>
public sealed record LibraryRootView(string Root, string Reason);
