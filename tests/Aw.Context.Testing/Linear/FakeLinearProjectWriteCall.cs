using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;

namespace Aw.Context.Testing.Linear;

/// <summary>One call <see cref="FakeContextLinearProjectWrites"/> would have sent to Linear: the method and the arguments that method takes, the rest null.</summary>
/// <param name="Method">The facade method: LiveProject, CreateProject, ChangeProject or PostProjectUpdate.</param>
/// <param name="ProjectId">The project the call named (every method but CreateProject).</param>
/// <param name="ClientId">The client id (CreateProject and PostProjectUpdate).</param>
/// <param name="Draft">The new project (CreateProject).</param>
/// <param name="Change">The fields sent (ChangeProject).</param>
/// <param name="Update">The status update (PostProjectUpdate).</param>
public sealed record FakeLinearProjectWriteCall(
    string Method,
    ExternalId? ProjectId = null,
    LinearClientId? ClientId = null,
    LinearProjectDraft? Draft = null,
    LinearProjectChange? Change = null,
    LinearProjectUpdateDraft? Update = null);
