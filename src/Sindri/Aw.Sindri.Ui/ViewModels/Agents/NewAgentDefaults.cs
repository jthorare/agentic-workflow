namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>The last choices used, read from the small file under the Sindri home (A7 owns the file).</summary>
/// <param name="Repo">The last repo; null for the first profile repo.</param>
/// <param name="Agent">The last agent's wire id; null for the first of <see cref="Agents"/>.</param>
internal sealed record NewAgentDefaults(string? Repo, string? Agent)
{
    /// <summary>The wire ids of the agents this computer may use, the default first; null offers all.</summary>
    public IReadOnlyList<string>? Agents { get; init; }
}
