using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.CardContracts.Settings;

/// <summary>An owner-pinned executable followed by its literal arguments. The runner never joins them into a shell command.</summary>
public sealed record ProofRunnerConfig(IReadOnlyList<string> Command, ProofRunnerMode Mode, int TimeoutSeconds = 300,
    bool NeedsSubjective = false, IReadOnlyList<string>? AllowedEnvKeys = null)
{
    private static readonly string[] _hooks =
        ["DOTNET_STARTUP_HOOKS", "NODE_OPTIONS", "BASH_ENV", "ENV", "PYTHONSTARTUP", "RUBYOPT", "GIT_SSH_COMMAND", "GIT_EXEC_PATH"];

    /// <summary>How a <see cref="ProofRunnerMode.PairedBenchmark"/> command is measured; null takes the defaults.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ProofBenchmarkConfig? Benchmark { get; init; }

    /// <summary>What a card without a policy of its own has to show; null lets the mode decide.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ProofPolicyMode? DefaultPolicy { get; init; }

    /// <summary>What a card of this board without a policy of its own has to show.</summary>
    /// <returns>The board's own word, else a measured value for a benchmark and an invariant for every other mode.</returns>
    public ProofPolicyMode EffectiveDefaultPolicy() =>
        DefaultPolicy ?? (Mode == ProofRunnerMode.PairedBenchmark ? ProofPolicyMode.MetricDelta : ProofPolicyMode.InvariantOnly);

    /// <summary>Checks the arguments, execution limit and environment names before recording a setting.</summary>
    public bool IsValid() => NamesAProgram()
        && Enum.IsDefined(Mode) && TimeoutSeconds is >= 10 and <= 900
        && Benchmark?.IsValid() != false && AsksWhatABoardMay()
        && (AllowedEnvKeys is null || AllowedEnvKeys.All(ValidKey));

    private bool NamesAProgram() => Command is { Count: > 0 } && !string.IsNullOrWhiteSpace(Command[0])
        && Command.All(static arg => arg is not null && !arg.Any(char.IsControl));

    // why not exempt: the owner exempts one commit of one card, never a whole board
    private bool AsksWhatABoardMay() => DefaultPolicy is null or ProofPolicyMode.MetricDelta or ProofPolicyMode.InvariantOnly;

    private static bool ValidKey(string key) => !string.IsNullOrEmpty(key) && !char.IsAsciiDigit(key[0])
        && key.All(static ch => char.IsAsciiLetterOrDigit(ch) || ch == '_')
        && !IsHook(key);

    // why: such a variable makes a program load code before its own first line
    private static bool IsHook(string key) => key.StartsWith("DYLD_", StringComparison.OrdinalIgnoreCase)
        || key.StartsWith("LD_", StringComparison.OrdinalIgnoreCase)
        || _hooks.Contains(key, StringComparer.OrdinalIgnoreCase);
}
