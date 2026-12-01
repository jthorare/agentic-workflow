using System.Globalization;
using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Infrastructure.Files;

/// <summary>
/// IHookBudgetStore over the box's state directory: the budgets from the environment, then policy/hook-budgets.json, then the
/// checked-in config/policy/hook-budgets.json built into this assembly; the check's state in meta/hook-costs/state.json (written to
/// a temporary file and renamed into place) and one flag file per session and hook in meta/hook-costs/over/.
/// </summary>
/// <param name="root">The state directory ($AW_STATE_DIR).</param>
/// <param name="environment">Reads an environment variable.</param>
internal sealed class FileHookBudgetStore(string root, Func<string, string?> environment) : IHookBudgetStore
{
    private const string DefaultsResource = "hook-budgets.json";
    private const string StateFile = "state.json";

    private readonly string _box = Path.Combine(root, "policy", "hook-budgets.json");
    private readonly string _directory = Path.Combine(root, "meta", "hook-costs");

    public async ValueTask<Result<HookBudgetSources>> Sources(IReadOnlyList<string> variables, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(variables);
        var overrides = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var variable in variables)
        {
            // The AW_HOOK_BUDGET_<HOOK>_<KEY> family: the name is built from the hook and the key (HookBudgetKeys.Variable).
            if (environment(variable) is { Length: > 0 } value)
            {
                overrides[variable] = value;
            }
        }

        return new HookBudgetSources(overrides, await ReadOrNull(_box, cancellationToken).ConfigureAwait(false), await Defaults(cancellationToken).ConfigureAwait(false), _box);
    }

    public async ValueTask<Result<string?>> State(CancellationToken cancellationToken) =>
        Results.Success(await ReadOrNull(Path.Combine(_directory, StateFile), cancellationToken).ConfigureAwait(false));

    public async ValueTask<Result<Unit>> Save(string state, IReadOnlyList<HookOverFlag> flags, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(flags);
        var over = Path.Combine(_directory, "over");
        var temp = Path.Combine(_directory, string.Create(CultureInfo.InvariantCulture, $".{StateFile}.{Environment.ProcessId}.{Path.GetRandomFileName()}.tmp"));
        try
        {
            _ = Directory.CreateDirectory(over);
            // Two flags can share a file name (session "a" with hook "b.c", session "a.b" with hook "c"). The budget check keeps one of them
            // (HookBudgetCheck: the other has no flag in the state), so this is a guard: the first one is written.
            var wanted = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var flag in flags.Where(static f => Safe(f.Session) && Safe(f.Hook)))
            {
                _ = wanted.TryAdd($"{flag.Session}.{flag.Hook}", flag.Text);
            }

            foreach (var stale in Directory.EnumerateFiles(over).Where(path => !wanted.ContainsKey(Path.GetFileName(path))))
            {
                File.Delete(stale);
            }

            foreach (var (name, text) in wanted)
            {
                await File.WriteAllTextAsync(Path.Combine(over, name), text, cancellationToken).ConfigureAwait(false);
            }

            await File.WriteAllTextAsync(temp, state, cancellationToken).ConfigureAwait(false);
            File.Move(temp, Path.Combine(_directory, StateFile), overwrite: true);
            return Results.Ok();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TryDelete(temp);
            return MetaErrors.HostUnreadable.With($"{_directory}: {exception.Message}");
        }
    }

    // A flag's name is <session>.<hook>, one file in over/: a part that could leave the folder writes nothing.
    private static bool Safe(string part) => part.Length > 0 && part.IndexOfAny(['/', '\\', '\0']) < 0 && !part.StartsWith('.');

    private static async ValueTask<string?> ReadOrNull(string path, CancellationToken cancellationToken)
    {
        try
        {
            return File.Exists(path) ? await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;   // A file that can't be read sets nothing: the next source decides.
        }
    }

    private static async ValueTask<string?> Defaults(CancellationToken cancellationToken)
    {
        var stream = typeof(FileHookBudgetStore).Assembly.GetManifestResourceStream(DefaultsResource);
        if (stream is null)
        {
            return null;
        }

        await using (stream.ConfigureAwait(false))
        {
            using var reader = new StreamReader(stream);
            return await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Best effort: a leftover temporary file is harmless.
        }
    }
}
