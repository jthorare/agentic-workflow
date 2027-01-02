using System.Globalization;
using Aw.Sindri.Core.CardContracts.Settings;

namespace Aw.Sindri.Host.Commands;

/// <summary>The proof runner's flags of 'sindri board settings'. A flag that is not given keeps what the board has.</summary>
internal sealed record ProofRunnerFlags
{
    internal const string Usage = " [--proof-runner-mode cli|ui-evidence|ui-driver|paired-benchmark] "
        + "[--proof-runner-timeout <seconds>] [--proof-runner-subjective <enabled>]"
        + " [--proof-default-policy metric-delta|invariant-only] [--benchmark-samples <n>] [--benchmark-noise-floor <percent>] [--proof-runner-env <name>]...";

    private const int DefaultTimeout = 300;

    private static readonly Dictionary<string, Func<ProofRunnerFlags, string, ProofRunnerFlags?>> _flags = new(StringComparer.Ordinal)
    {
        ["--proof-runner-mode"] = static (flags, word) => flags.Mode is null && ModeOf(word) is { } mode ? flags with { Mode = mode } : null,
        ["--proof-runner-timeout"] = static (flags, word) =>
            flags.Timeout is null && BoardSettingsVerb.Number(word) is { } seconds ? flags with { Timeout = seconds } : null,
        ["--proof-runner-subjective"] = static (flags, word) =>
            flags.Subjective is null && BoardSettingsVerb.OnOff(word) is { } on ? flags with { Subjective = on } : null,
        ["--proof-default-policy"] = static (flags, word) => flags.Policy is null && CardProofPolicyVerbs.ModeOf(word) is { } mode
            && mode != ProofPolicyMode.Exempt ? flags with { Policy = mode } : null,
        ["--benchmark-samples"] = static (flags, word) =>
            flags.Samples is null && BoardSettingsVerb.Number(word) is { } count ? flags with { Samples = count } : null,
        ["--benchmark-noise-floor"] = static (flags, word) =>
            flags.NoiseFloor is null && double.TryParse(word, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var percent)
                ? flags with { NoiseFloor = percent } : null,
        ["--proof-runner-env"] = static (flags, word) => flags with { Env = [.. flags.Env ?? [], word] },
    };

    /// <summary>The program and its arguments.</summary>
    internal IReadOnlyList<string>? Command { get; init; }

    private ProofRunnerMode? Mode { get; init; }

    private int? Timeout { get; init; }

    private bool? Subjective { get; init; }

    private ProofPolicyMode? Policy { get; init; }

    private int? Samples { get; init; }

    private double? NoiseFloor { get; init; }

    private IReadOnlyList<string>? Env { get; init; }

    /// <summary>Whether any flag was given.</summary>
    internal bool Says => Command is not null || ChangesOnly;

    /// <summary>Whether the board's own command stays and only its settings change.</summary>
    internal bool ChangesOnly => Command is null
        && (Mode is not null || Timeout is not null || Subjective is not null || Policy is not null || Samples is not null || NoiseFloor is not null
            || Env is not null);

    /// <summary>Whether a word is one of these flags.</summary>
    /// <param name="word">The word.</param>
    /// <returns>True when it is.</returns>
    internal static bool Takes(string word) => _flags.ContainsKey(word);

    /// <summary>Adds one flag.</summary>
    /// <param name="word">The flag.</param>
    /// <param name="value">Its value.</param>
    /// <returns>The flags, or null for a flag that is given twice or has a value it can't take.</returns>
    internal ProofRunnerFlags? With(string word, string value) => _flags[word](this, value);

    /// <summary>The board's command after the change.</summary>
    /// <param name="kept">What the board has now; null for a board without a command, or when a new command replaces it.</param>
    /// <returns>The command, or null when there is none to change.</returns>
    internal ProofRunnerConfig? Apply(ProofRunnerConfig? kept)
    {
        if ((Command ?? kept?.Command) is not { } command)
        {
            return null;
        }

        var old = kept ?? new ProofRunnerConfig(command, ProofRunnerMode.CliStdout, DefaultTimeout);
        return old with
        {
            Command = command,
            Mode = Mode ?? old.Mode,
            TimeoutSeconds = Timeout ?? old.TimeoutSeconds,
            NeedsSubjective = Subjective ?? old.NeedsSubjective,
            AllowedEnvKeys = Env ?? old.AllowedEnvKeys,
            DefaultPolicy = Policy ?? old.DefaultPolicy,
            Benchmark = Measured(old.Benchmark),
        };
    }

    private ProofBenchmarkConfig? Measured(ProofBenchmarkConfig? kept)
    {
        if (Samples is null && NoiseFloor is null)
        {
            return kept;
        }

        var old = kept ?? new ProofBenchmarkConfig();
        return old with { Samples = Samples ?? old.Samples, NoiseFloorPercent = NoiseFloor ?? old.NoiseFloorPercent };
    }

    internal static ProofRunnerMode? ModeOf(string word) => word switch
    {
        "cli" => ProofRunnerMode.CliStdout,
        "ui-evidence" => ProofRunnerMode.UiEvidencePack,
        "ui-driver" => ProofRunnerMode.UiDriverPack,
        "paired-benchmark" => ProofRunnerMode.PairedBenchmark,
        _ => null,
    };
}
