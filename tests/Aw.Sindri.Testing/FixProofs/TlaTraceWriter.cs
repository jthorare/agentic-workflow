using System.Collections.Frozen;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Aw.Sindri.Testing.FixProofs;

/// <summary>
/// Records what a test saw the real code do, one line per step, so TLC can compare it with a TLA+ spec (schemas/sindri-trace.v1.schema.json).
/// It writes only when <see cref="DirectoryVariable"/> names a folder. Otherwise a step does nothing and never asks for the state.
/// A name or value the schema refuses throws, because it would become TLA+ text.
/// </summary>
public sealed partial class TlaTraceWriter
{
    /// <summary>The folder the traces go to.</summary>
    public const string DirectoryVariable = "SINDRI_PROOF_TRACE_DIR";

    /// <summary>The format's name, in every line.</summary>
    public const string Format = "sindri-trace/v1";

    /// <summary>The action of the first line.</summary>
    public const string FirstAction = "Init";

    internal const int MaxSteps = 500;
    internal const int MaxFileBytes = 256 * 1024;
    private const int MaxKeys = 32;
    private const int MaxItems = 64;
    private const int MaxText = 256;
    private const int MaxDepth = 4;

    /// <summary>The words TLA+ keeps for itself.</summary>
    internal static readonly FrozenSet<string> Reserved = FrozenSet.Create(
        StringComparer.Ordinal,
        "ACTION", "ASSUME", "ASSUMPTION", "AXIOM", "BY", "CASE", "CHOOSE", "CONSTANT", "CONSTANTS", "COROLLARY", "DEF", "DEFINE", "DEFS", "DOMAIN", "ELSE", "ENABLED", "EXCEPT",
        "EXTENDS", "FALSE", "HAVE", "HIDE", "IF", "IN", "INSTANCE", "LAMBDA", "LEMMA", "LET", "LOCAL", "MODULE", "NEW", "OBVIOUS", "OMITTED", "ONLY", "OTHER", "PICK", "PROOF",
        "PROPOSITION", "PROVE", "QED", "RECURSIVE", "STATE", "SUBSET", "SUFFICES", "TAKE", "TEMPORAL", "THEN", "THEOREM", "TRUE", "UNCHANGED", "UNION", "USE", "VARIABLE",
        "VARIABLES", "WITH", "WITNESS");

    private readonly Lock _lock = new();
    private readonly Dictionary<string, Dictionary<string, string>> _aliases = new(StringComparer.Ordinal);
    private readonly string _spec;
    private readonly string _scenario;
    private readonly string? _file;
    private int _steps;
    private long _bytes;

    private TlaTraceWriter(string spec, string scenario, string? file)
    {
        _spec = spec;
        _scenario = scenario;
        _file = file;
    }

    /// <summary>Starts the trace of one scenario. An older file of the same scenario is replaced.</summary>
    /// <param name="spec">The spec's name under specs/tla/.</param>
    /// <param name="scenario">What the test does, as a file name.</param>
    /// <returns>The writer.</returns>
    public static TlaTraceWriter Start(string spec, string scenario) => Start(spec, scenario, Environment.GetEnvironmentVariable(DirectoryVariable));

    internal static TlaTraceWriter Start(string spec, string scenario, string? folder)
    {
        if (string.IsNullOrEmpty(folder))
        {
            return new TlaTraceWriter(spec, scenario, file: null);
        }

        CheckName(spec);
        if (!ScenarioShape.IsMatch(scenario))
        {
            throw new ArgumentException($"'{scenario}' is no scenario name: use 1 to 64 letters, digits, '.', '_' or '-', a letter or digit first", nameof(scenario));
        }

        var file = Path.Combine(folder, spec, scenario + ".trace.jsonl");
        _ = Directory.CreateDirectory(Path.GetDirectoryName(file)!); // why: the path was just joined from a folder and a name
        File.WriteAllText(file, string.Empty);
        return new TlaTraceWriter(spec, scenario, file);
    }

    /// <summary>A short name for an id, such as 'c1' for the first card. The model knows only these. Same kind and id, same name; upper and lower case are the same id.</summary>
    /// <param name="kind">The letters before the number, such as 'c' for cards and 'h' for commits.</param>
    /// <param name="rawId">The real id.</param>
    /// <returns>The kind and the id's place in the order this trace first named it.</returns>
    public string Alias(string kind, string rawId)
    {
        ArgumentException.ThrowIfNullOrEmpty(rawId);
        if (!KindShape.IsMatch(kind))
        {
            throw new ArgumentException($"'{kind}' is no kind: use 1 to 16 small letters", nameof(kind));
        }

        lock (_lock)
        {
            if (!_aliases.TryGetValue(kind, out var known))
            {
                _aliases[kind] = known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }

            if (!known.TryGetValue(rawId, out var alias))
            {
                known[rawId] = alias = kind + (known.Count + 1).ToString(CultureInfo.InvariantCulture);
            }

            return alias;
        }
    }

    /// <summary>Writes one step. The first one is <see cref="FirstAction"/>.</summary>
    /// <param name="action">The step, by the name the spec's trace module gives it.</param>
    /// <param name="state">The state after the step, by the spec's variable names. Called only when the trace is written.</param>
    public void Step(string action, Func<JsonObject> state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (_file is null)
        {
            return;
        }

        CheckName(action);
        var seen = state();
        CheckObject(seen, depth: 2);
        lock (_lock)
        {
            if (string.Equals(action, FirstAction, StringComparison.Ordinal) != (_steps == 0))
            {
                throw new InvalidOperationException($"A trace starts with '{FirstAction}', once; step {(_steps + 1).ToString(CultureInfo.InvariantCulture)} is '{action}'");
            }

            var line = new JsonObject
            {
                ["schema"] = Format,
                ["spec"] = _spec,
                ["scenario"] = _scenario,
                ["step"] = _steps + 1,
                ["action"] = action,
                ["state"] = seen.DeepClone(),
            }.ToJsonString() + "\n";
            var size = Encoding.UTF8.GetByteCount(line);
            if (_steps == MaxSteps || _bytes + size > MaxFileBytes)
            {
                throw new InvalidOperationException($"The trace '{_scenario}' is too long: at most {MaxSteps.ToString(CultureInfo.InvariantCulture)} steps and {MaxFileBytes.ToString(CultureInfo.InvariantCulture)} bytes");
            }

            File.AppendAllText(_file, line);
            _steps++;
            _bytes += size;
        }
    }

    private static void CheckName(string name)
    {
        if (!NameShape.IsMatch(name) || Reserved.Contains(name))
        {
            throw new ArgumentException($"'{name}' can't be a name in a trace: use a letter, then up to 63 letters, digits or '_', and no TLA+ word", nameof(name));
        }
    }

    // the record itself is depth 1 and its state depth 2
    private static void CheckObject(JsonObject value, int depth)
    {
        if (value.Count is 0 or > MaxKeys)
        {
            throw new ArgumentException($"An object in a trace has 1 to {MaxKeys.ToString(CultureInfo.InvariantCulture)} keys, not {value.Count.ToString(CultureInfo.InvariantCulture)}", nameof(value));
        }

        foreach (var (key, item) in value)
        {
            CheckName(key);
            CheckValue(item, depth + 1);
        }
    }

    private static void CheckValue(JsonNode? value, int depth)
    {
        if (value is JsonObject or JsonArray && depth > MaxDepth)
        {
            throw new ArgumentException($"A trace is at most {MaxDepth.ToString(CultureInfo.InvariantCulture)} levels deep", nameof(value));
        }

        switch (value)
        {
            case JsonObject nested:
                CheckObject(nested, depth);
                break;
            case JsonArray { Count: <= MaxItems } items:
                foreach (var item in items)
                {
                    CheckValue(item, depth + 1);
                }

                break;
            case JsonValue scalar when IsScalar(scalar):
                break;
            default:
                throw new ArgumentException($"A trace holds printable ASCII text up to {MaxText.ToString(CultureInfo.InvariantCulture)} characters, whole numbers, true, false, and lists of up to {MaxItems.ToString(CultureInfo.InvariantCulture)} items", nameof(value));
        }
    }

    // why the limit: TLC's numbers have 32 bits
    private static bool IsScalar(JsonValue value) => value.GetValueKind() switch
    {
        JsonValueKind.True or JsonValueKind.False => true,
        JsonValueKind.String => value.GetValue<string>() is { Length: <= MaxText } text && text.All(static c => c is >= ' ' and <= '~'),
        JsonValueKind.Number => long.TryParse(value.ToJsonString(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) && number is >= -int.MaxValue and <= int.MaxValue,
        JsonValueKind.Undefined or JsonValueKind.Object or JsonValueKind.Array or JsonValueKind.Null or _ => false,
    };

    [GeneratedRegex(@"^(?!WF_|SF_)[A-Za-z][A-Za-z0-9_]{0,63}\z", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NameShape { get; }

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,63}\z", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ScenarioShape { get; }

    [GeneratedRegex(@"^[a-z]{1,16}\z", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex KindShape { get; }
}
