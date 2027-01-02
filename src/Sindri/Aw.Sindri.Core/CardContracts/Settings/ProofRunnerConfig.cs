namespace Aw.Sindri.Core.CardContracts.Settings;

/// <summary>An owner-pinned executable followed by its literal arguments. The runner never joins them into a shell command.</summary>
public sealed record ProofRunnerConfig(IReadOnlyList<string> Command, ProofRunnerMode Mode, int TimeoutSeconds = 300,
    bool NeedsSubjective = false, IReadOnlyList<string>? AllowedEnvKeys = null)
{
    /// <summary>Checks the arguments, execution limit and environment names before recording a setting.</summary>
    public bool IsValid() => Command is { Count: > 0 } && !string.IsNullOrWhiteSpace(Command[0])
        && Command.All(static arg => arg is not null && !arg.Any(char.IsControl))
        && Enum.IsDefined(Mode) && TimeoutSeconds is >= 10 and <= 900
        && (AllowedEnvKeys is null || AllowedEnvKeys.All(ValidKey));

    private static bool ValidKey(string key) => !string.IsNullOrEmpty(key) && !char.IsAsciiDigit(key[0])
        && key.All(static ch => char.IsAsciiLetterOrDigit(ch) || ch == '_');
}
