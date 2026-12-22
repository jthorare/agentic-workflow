using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Profile;

/// <summary>The profile's 'workflow.docs:' block (line spec §7.6, Appendix D).</summary>
/// <param name="Globs">The paths docs sync may write (default docs/** and *.md): globs relative to the repo.</param>
/// <param name="Sync">'on' or 'off' (default on; PB spec PB6): 'off' opts the repo out and the babysitter skips docs sync.</param>
/// <param name="LivingDocs">Repo-relative globs of git-tracked living docs (for example 'infra/projects/**/*.md'): the repo-docs pass indexes them beside the doc globs, once per path, never past index.denyPaths. Unset (the default) is off, and the key is left out of the canonical JSON so an existing profile's hash holds.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DocsSettings(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Globs = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Sync = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? LivingDocs = null);
