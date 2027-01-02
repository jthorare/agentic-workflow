namespace Aw.Sindri.Contracts.Setup.Http;

/// <summary>Write the default profile when none exists ('sindri profile init', setup-once spec §5.1); it never replaces one.</summary>
public sealed record InitProfileRequest;
