using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Context.Core;
using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Features.Boards;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

internal static partial class BoardTools
{
    private const string BeforeSkills = "beforeSkills";

    private static Tool BindingSaveTool { get; } = new()
    {
        Name = BindingSave,
        Description = "Create or update a board column rule. With 'workflow': a column-to-workflow binding that pins the workflow's active "
            + "revision and spec hash; self-trigger loops and inactive workflows are refused. Only a person saves or changes a rule with a "
            + "workflow; an agent session is refused with SND-AUTH-002. With 'skills' and event 'enter': the first skill is typed to the card's "
            + "agent. With both: the workflow runs first, its run_outcome 'needs_skill' sends the first skill, 'done' moves the card to "
            + "outcomeDestination when auto-move is on, and any other end leaves the card. A move by a person, an agent or a run sends it, and "
            + "so does a pull request that moves the card to In Review. Linear sync, a pasted issue, adding a card and accepting from triage "
            + "don't. A skill name is checked only when the board has a repo with a checkout on this computer; else it is saved unchecked and "
            + "the card says when its agent has no such skill. Claude Code, Codex and Antigravity can run one.",
        InputSchema = ContextTools.Schema(new JsonObject
        {
            ["board"] = BoardIdProp,
            ["column"] = ContextTools.Property("string", "Board column name to watch (case-insensitive match)"),
            ["event"] = ContextTools.Property("string", "Trigger event kind: 'enter', 'exit' or 'action'", bounds: new ContextTools.PropertyBounds(Allowed: ["enter", "exit", "action"])),
            ["workflow"] = ContextTools.Property("string", "Owner-only: active workflow slug to dispatch, e.g. bug-to-pr. With 'skills' it runs "
                + "before them. On a column's own rule, left out keeps the rule's workflow and an empty string takes it away"),
            ["workflowOrder"] = ContextTools.Property("string", "When the workflow of a column's own rule runs; it is the default. Given without "
                + "'skills', it adds the workflow to the column's saved rule", bounds: new ContextTools.PropertyBounds(Allowed: [BeforeSkills])),
            ["skills"] = new JsonObject
            {
                ["type"] = "array",
                ["description"] = "The column's skills, 1 to 20; the first is sent when a card enters, each next one when the agent ends the one before with 'done'. A second save for the column replaces the list.",
                ["items"] = new JsonObject
                {
                    ["type"] = "object",
                    ["additionalProperties"] = false,
                    ["required"] = new JsonArray("skill"),
                    ["properties"] = new JsonObject
                    {
                        ["skill"] = ContextTools.Property("string", "Installed skill name, 'name' or 'plugin:name'"),
                        ["input"] = ContextTools.Property("string", "The card's value typed after the name", bounds: new ContextTools.PropertyBounds(Allowed: ["none", "pull", "ticket", "branch", "path"])),
                        ["output"] = ContextTools.Property("string", "The output name, when input is 'path'. Left out or 'spec': the spec an earlier skill reported, else the card's newest evidence link that is a .md path in the repo, one with 'spec' in it first"),
                        ["args"] = ContextTools.Property("string", "Fixed arguments typed after the value, at most 200 characters, one space between two, e.g. '--no-champion'. Each starts with a letter or digit, after at most two dashes, and holds only letters, digits and . _ : / = , + -. They are the rule's, never the card's"),
                    },
                },
            },
            ["workflows"] = new JsonObject
            {
                ["type"] = "array",
                ["description"] = "Slugs of active workflows the column offers its card's agent, 20 at most; for a column's own rule. Left out, "
                    + "the list stays; empty, it is cleared. The column's guidance is written by a person only.",
                ["items"] = new JsonObject { ["type"] = "string" },
            },
            ["memoryNames"] = new JsonObject
            {
                ["type"] = "array",
                ["description"] = "Owner-only: memory names recalled into the column's brief, 5 at most; for a column's own rule."
                    + " Left out, the list stays; empty clears both memoryNames and memoryLimit. Agent sessions are refused with SND-AUTH-002.",
                ["items"] = new JsonObject { ["type"] = "string" },
            },
            ["memoryLimit"] = MemoryLimitProp(),
            ["clearMemoryNames"] = ContextTools.Property(
                "boolean",
                "Owner-only: when true, clears both memoryNames and memoryLimit on the column rule. Agent sessions are refused with SND-AUTH-002"),
            ["actionName"] = ContextTools.Property("string", "Required action name when event is 'action'"),
            ["outcomeDestination"] = ContextTools.Property("string", "Optional column to move the card to when the bound workflow succeeds and "
                + "auto-move is enabled. With 'skills': also the column for 'done' of the last skill, whatever auto-move says"),
            ["outcomeRoutes"] = RoutesProp(),
            ["maxAutoEntries"] = Limit(),
            ["id"] = ContextTools.Property("string", "Optional existing binding id ('bnd_...') to update in place"),
            ["hasIssue"] = ContextTools.Property("boolean", "Optional filter: require cards with (true) or without (false) a linked issue key"),
            ["hasPr"] = ContextTools.Property("boolean", "Optional filter: require cards with (true) or without (false) a linked primary PR"),
            ["issueKeyPrefix"] = ContextTools.Property("string", "Optional filter: require issue key starting with this prefix, e.g. ENG-"),
            ["sourceKind"] = ContextTools.Property("string", "Optional filter: require card source kind ('linear' or 'local')"),
            ["titleContains"] = ContextTools.Property("string", "Optional filter: require card title containing this substring"),
        }, required: ["board", "column", "event"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = false, DestructiveHint = false, IdempotentHint = true, OpenWorldHint = false },
    };

    private static JsonObject RoutesProp()
    {
        var words = new JsonObject();
        foreach (var word in ColumnOutcomes.Words.Except(["blocked", "needs-answer"], StringComparer.Ordinal))
        {
            words[word] = ContextTools.Property("string", "Board column");
        }

        return new JsonObject
        {
            ["type"] = "object",
            ["description"] = "With 'skills' only: the column the card goes to for each outcome the agent gives board_card_finish. An outcome without a column leaves the card and asks the person. Left out, a saved rule keeps its routes; {} takes them away.",
            ["additionalProperties"] = false,
            ["properties"] = words,
        };
    }

    private static Result<IReadOnlyDictionary<string, string>?> ReadOutcomeRoutes(IDictionary<string, JsonElement>? arguments)
    {
        if (arguments is null || !arguments.TryGetValue("outcomeRoutes", out var routes) || routes.ValueKind == JsonValueKind.Null)
        {
            return Kernel.Results.Success<IReadOnlyDictionary<string, string>?>(value: null);
        }

        if (routes.ValueKind != JsonValueKind.Object || routes.EnumerateObject().Any(static p => p.Value.ValueKind != JsonValueKind.String))
        {
            return ContextErrors.McpArgumentsInvalid.With($"{BindingSave} needs 'outcomeRoutes', a map such as {{\"findings\": \"Address review\"}}");
        }

        var read = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var route in routes.EnumerateObject())
        {
            read[route.Name] = route.Value.GetString()!;   // why: a String kind always has a string
        }

        return read;
    }

    private static JsonObject Limit()
    {
        var limit = ContextTools.Property("integer", "With event 'enter': how many times a card may enter the column on its own before a person has to move it (default 1). Give every column of a loop 2 or more, e.g. 3 for Review and Address review; any other circle is refused", minimum: 1);
        limit["maximum"] = BoardAutoChain.MostEntries;
        return limit;
    }

    private static JsonObject MemoryLimitProp()
    {
        var limit = ContextTools.Property(
            "integer",
            "Owner-only: maximum scoped memory facts recalled into the column brief (1 to 15, default 5). Agent sessions are refused with SND-AUTH-002",
            minimum: BoardBindings.MinMemoryLimit);
        limit["maximum"] = BoardBindings.MaxMemoryLimit;
        return limit;
    }

    private static Result<(IReadOnlyList<string>? Names, int? Limit, bool Clear)> ReadMemorySettings(IDictionary<string, JsonElement>? arguments)
    {
        var names = McpArguments.OptionalStringArray(BindingSave, arguments, "memoryNames");
        var limit = McpArguments.OptionalLong(BindingSave, arguments, "memoryLimit", min: BoardBindings.MinMemoryLimit, max: BoardBindings.MaxMemoryLimit);
        var clear = McpArguments.OptionalBool(BindingSave, arguments, "clearMemoryNames");
        return McpArguments.FirstError(McpArguments.Failed(names), McpArguments.Failed(limit), McpArguments.Failed(clear)) is { } error
            ? error
            : (names.Value, (int?)limit.Value, clear.Value ?? false);
    }

    private static Result<IReadOnlyList<BoardColumnSkill>?> ReadColumnSkills(IDictionary<string, JsonElement>? arguments)
    {
        if (arguments is null || !arguments.TryGetValue("skills", out var list) || list.ValueKind == JsonValueKind.Null)
        {
            return Kernel.Results.Success<IReadOnlyList<BoardColumnSkill>?>(value: null);
        }

        List<BoardColumnSkill> skills = [];
        foreach (var item in list.ValueKind == JsonValueKind.Array ? list.EnumerateArray().ToList() : [list])
        {
            if (ReadColumnSkill(item) is not { } skill)
            {
                return ContextErrors.McpArgumentsInvalid.With(
                    $"{BindingSave} needs 'skills', a list of {{\"skill\": \"prChampion\", \"input\": \"pull\"}}, where input is none, pull, ticket, branch or path (with 'output'), and 'args' is a string of fixed arguments");
            }

            skills.Add(skill);
        }

        return skills;
    }

    private static Result<IReadOnlyList<string>?> ReadOffered(IDictionary<string, JsonElement>? arguments)
    {
        if (arguments is null || !arguments.TryGetValue("workflows", out var list) || list.ValueKind == JsonValueKind.Null)
        {
            return Kernel.Results.Success<IReadOnlyList<string>?>(value: null);
        }

        // why: a String kind always has a string
        return list.ValueKind == JsonValueKind.Array && list.EnumerateArray().All(static w => w.ValueKind == JsonValueKind.String)
            ? Kernel.Results.Success<IReadOnlyList<string>?>([.. list.EnumerateArray().Select(static w => w.GetString()!)])
            : ContextErrors.McpArgumentsInvalid.With($"{BindingSave} needs 'workflows', a list of workflow slugs such as [\"bug-to-pr\"]");
    }

    private static BoardColumnSkill? ReadColumnSkill(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object
            || item.EnumerateObject().Any(static p => p.Name is not ("skill" or "input" or "output" or "args") || p.Value.ValueKind != JsonValueKind.String)
            || !item.TryGetProperty("skill", out var name))
        {
            return null;
        }

        var input = ColumnSkillInput.None;
        if (item.TryGetProperty("input", out var word) && !Enum.GetValues<ColumnSkillInput>().Any(v => Named(v, word.GetString(), ref input)))
        {
            return null;
        }

        // why: a String kind always has a string
        return new BoardColumnSkill(name.GetString()!, input) { Output = Text(item, "output"), Args = Text(item, "args") };
    }

    private static string? Text(JsonElement item, string name) => item.TryGetProperty(name, out var value) ? value.GetString() : null;

    private static bool Named(ColumnSkillInput value, string? word, ref ColumnSkillInput input)
    {
        var named = string.Equals(value.ToString(), word, StringComparison.OrdinalIgnoreCase);
        input = named ? value : input;
        return named;
    }
}
