using Aw.Kernel;

namespace Aw.Sindri.Core.Profile;

/// <summary>Checks the profile's 'boards:' block.</summary>
internal static class BoardRules
{
    internal static Error? Check(BoardSettings? boards) =>
        boards is null ? null : Limits(boards) ?? Pressure(boards.HostPressure ?? new BoardHostPressureSettings());

    private static Error? Limits(BoardSettings boards) =>
        NotNegative("maxConcurrentAgents", boards.MaxConcurrentAgents, "no limit") ?? NotNegative("maxOpenAgents", boards.MaxOpenAgents, "no limit");

    private static Error? Pressure(BoardHostPressureSettings pressure) =>
        NotNegative("hostPressure.maxSwapOutMiB", pressure.MaxSwapOutMiB, "off")
        ?? NotNegative("hostPressure.maxLoadPercent", pressure.MaxLoadPercent, "off")
        ?? NotNegative("hostPressure.maxHeavyWaiting", pressure.MaxHeavyWaiting, "off");

    private static Error? NotNegative(string key, int? value, string zero) =>
        value is < 0 ? SindriErrors.ProfileInvalid.With($"boards.{key}: must be 0 ({zero}) or a whole number above 0") : null;
}
