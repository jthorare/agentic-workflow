using System.Text.RegularExpressions;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Commands;

/// <summary>Every flag that the usage text or 'sindri help' names for a 'sindri board card' verb is one the verb takes: the command goes out instead of answering with the usage.</summary>
public sealed partial class BoardCardUsageTests
{
    private const string Prefix = "board card ";

    private static readonly string[] _verbs = ["add", "link", "reopen", "details", "hands-off", "move", "remove", "restore", "reply", "show"];

    public static TheoryData<string, string> NamedFlags()
    {
        var rows = new TheoryData<string, string>();
        foreach (var (form, flag) in UsageForms().Concat(HelpForms()).SelectMany(static form => Flags.Matches(form).Select(m => (form, m.Value))).Distinct())
        {
            rows.Add(form, flag);
        }

        return rows;
    }

    [Theory, Trait("Lane", "unit")]
    [MemberData(nameof(NamedFlags))]
    public async Task A_flag_the_usage_names_is_one_the_verb_takes(string form, string flag)
    {
        var api = new RoutedApi();
        await using var output = new StringWriter();
        await using var error = new StringWriter();
        using var client = new ControlPlaneClient(FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3)), SliceHarness.Json, handler: api);
        var verbs = new BoardCardVerbs(client, new Output(output, error, SliceHarness.Json), stdoutIsTerminal: static () => true, stdin: static () => new StringReader("a line"));

        _ = await verbs.Run(Args(form, flag), TestContext.Current.CancellationToken);

        Assert.DoesNotContain("usage:", error.ToString(), StringComparison.Ordinal);
        Assert.NotEmpty(api.Calls);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_usage_and_the_help_name_every_card_verb()
    {
        Assert.Equal(_verbs, UsageForms().Select(Verb).Distinct(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.Equal(_verbs, HelpForms().Select(Verb).Distinct(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_usage_and_the_help_name_every_flag_a_verb_takes()
    {
        foreach (var verb in _verbs)
        {
            foreach (var forms in new[] { UsageForms(), HelpForms() })
            {
                var named = forms.Where(f => string.Equals(Verb(f), verb, StringComparison.Ordinal)).SelectMany(static f => Flags.Matches(f).Select(static m => m.Value)).ToHashSet(StringComparer.Ordinal);

                Assert.Empty(BoardCardVerbs.Taken(verb).Where(flag => !named.Contains(flag)).Select(flag => verb + " " + flag));
            }
        }
    }

    private static string[] UsageForms() => BoardCardVerbs.Usage[Prefix.Length..].Split(" | " + Prefix);

    // a help line is the form, three spaces, then what it does; 'wake' is another class's verb (CardWakeVerbs), with its own usage
    private static string[] HelpForms() =>
    [
        .. Usage.Text.Split('\n').Select(static l => l.Trim()).Where(static l => l.StartsWith("sindri " + Prefix, StringComparison.Ordinal) && !l.StartsWith("sindri " + Prefix + "wake ", StringComparison.Ordinal))
            .Select(static l => l.Split("   ", 2)[0][("sindri " + Prefix).Length..]),
    ];

    private static string Verb(string form) => form.Split(' ', 2)[0];

    // the verb, a card, what the form requires, and the flag: a choice between flags gives the one asked for, else its first
    private static string[] Args(string form, string flag)
    {
        List<string> args = [Verb(form), "x"];
        foreach (var part in Parts.Matches(form).Select(static m => m.Value))
        {
            var choices = part.Trim('(', ')', '[', ']').Split(" | ");
            var choice = Array.Find(choices, c => string.Equals(c.Split(' ', 2)[0], flag, StringComparison.Ordinal)) ?? (part.StartsWith('[') ? null : choices[0]);
            if (choice is not null)
            {
                args.AddRange(choice.Contains('<', StringComparison.Ordinal) ? [choice.Split(' ', 2)[0], "1"] : [choice]);
            }
        }

        return [.. args];
    }

    [GeneratedRegex("--[a-z-]+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Flags { get; }

    // a choice in parentheses, an option in brackets, or a required flag with its value
    [GeneratedRegex(@"\([^)]*\)|\[[^\]]*\]|--[a-z-]+ <[^>]*>", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Parts { get; }
}
