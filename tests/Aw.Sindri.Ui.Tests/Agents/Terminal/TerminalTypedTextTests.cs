using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Tests.Agents.Terminal;

/// <summary>
/// Every character a keyboard types arrives once in each of the four terminals (issue 7054). On X11 Avalonia gives a key no KeySymbol when its Key enum has no name
/// for the character (Shift with a digit, an umlaut, the euro sign, a composed accent): the character comes only as a text input, and only when nobody took the key.
/// </summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class TerminalTypedTextTests
{
    public static TheoryData<string> Terminals => [.. TypedTerminal.All];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(Terminals))]
    public Task Shift_with_a_digit_types_its_character_once(string terminal) => In(terminal, static pane =>
    {
        const string shifted = ")!@#$%^&*(";
        for (var digit = 0; digit <= 9; digit++)
        {
            _ = Press(pane.Window, Key.D0 + digit, RawInputModifiers.Shift, PhysicalKey.Digit0 + digit, symbol: null, shifted[digit].ToString());
        }

        Assert.Equal(shifted.Select(static c => c.ToString()), Texts(pane), StringComparer.Ordinal);
    });

    [Theory]
    [MemberData(nameof(Terminals))]
    public Task Umlauts_AltGr_characters_and_composed_accents_arrive(string terminal) => In(terminal, static pane =>
    {
        _ = Press(pane.Window, Key.OemOpenBrackets, RawInputModifiers.None, PhysicalKey.BracketLeft, symbol: null, "ü");
        _ = Press(pane.Window, Key.OemMinus, RawInputModifiers.None, PhysicalKey.Minus, symbol: null, "ß");
        _ = Press(pane.Window, Key.Q, RawInputModifiers.None, PhysicalKey.Q, symbol: null, "@");
        _ = Press(pane.Window, Key.E, RawInputModifiers.None, PhysicalKey.E, symbol: null, "€");
        _ = Press(pane.Window, Key.None, RawInputModifiers.None, PhysicalKey.None, symbol: null, "â");

        Assert.Equal(["ü", "ß", "@", "€", "â"], Texts(pane));
    });

    [Theory]
    [MemberData(nameof(Terminals))]
    public Task A_key_with_a_symbol_arrives_once_and_a_key_with_neither_symbol_nor_text_sends_nothing(string terminal) => In(terminal, static pane =>
    {
        _ = Press(pane.Window, Key.A, RawInputModifiers.None, PhysicalKey.A, "a", "a");
        _ = Press(pane.Window, Key.LeftShift, RawInputModifiers.None, PhysicalKey.ShiftLeft, symbol: null, text: null);
        _ = Press(pane.Window, Key.OemMinus, RawInputModifiers.Shift, PhysicalKey.Minus, "_", "_");

        Assert.Equal(["a", "_"], Texts(pane));
    });

    [Theory]
    [MemberData(nameof(Terminals))]
    public Task The_command_keys_stay_keys_and_are_never_offered_as_text(string terminal) => In(terminal, static pane =>
    {
        Assert.True(Press(pane.Window, Key.C, RawInputModifiers.Control, PhysicalKey.C, symbol: null, "c"));
        Assert.True(Press(pane.Window, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, symbol: null, "x"));
        Assert.True(Press(pane.Window, Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, symbol: null, "x"));
        Assert.True(Press(pane.Window, Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, symbol: null, "x"));
        Assert.True(Press(pane.Window, Key.B, RawInputModifiers.Alt, PhysicalKey.B, symbol: null, "x"));

        Assert.Empty(Texts(pane));
        Assert.Equal(["C-c", "Escape", "Tab", "Up", "M-b"], Read(pane, "key"));
    });

    // On a layout with no Latin letters the J key has no symbol: the page around the terminal must not take it as its own J.
    [Theory]
    [MemberData(nameof(Terminals))]
    public Task A_key_that_waits_for_its_text_never_reaches_the_page_around_the_terminal(string terminal) => In(terminal, static pane =>
    {
        var seen = 0;
        pane.Around.AddHandler(InputElement.KeyDownEvent, (_, _) => seen++, RoutingStrategies.Bubble);

        _ = Press(pane.Window, Key.J, RawInputModifiers.None, PhysicalKey.J, symbol: null, "о");

        Assert.Equal(["о"], Texts(pane));
        Assert.Equal(0, seen);
    });

    private static Task<bool> In(string terminal, Action<TypedTerminal> body) =>
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(TerminalTypedTextTests).Assembly).Dispatch(async () =>
        {
            using var pane = await TypedTerminal.Open(terminal, Token);
            body(pane);
            return true;
        }, Token);

    // What Avalonia's X11Window.DispatchInput does with one key press: the key first, then its text, but only when nobody took the key. Answers whether it was taken.
    private static bool Press(Window window, Key key, RawInputModifiers modifiers, PhysicalKey physical, string? symbol, string? text)
    {
        var taken = false;
        void Last(object? sender, KeyEventArgs e) => taken = e.Handled;
        window.AddHandler(InputElement.KeyDownEvent, Last, RoutingStrategies.Bubble, handledEventsToo: true);
        window.KeyPress(key, modifiers, physical, symbol);
        window.RemoveHandler(InputElement.KeyDownEvent, Last);
        if (!taken && text is not null)
        {
            window.KeyTextInput(text);
        }

        TypedTerminal.Settle(window);
        return taken;
    }

    private static List<string?> Texts(TypedTerminal pane) => Read(pane, "text");

    // The key messages the pane sent: "text" holds typed characters, "key" a tmux key name.
    private static List<string?> Read(TypedTerminal pane, string field)
    {
        var values = new List<string?>();
        foreach (var json in pane.Sent())
        {
            using var message = JsonDocument.Parse(json);
            if (string.Equals(message.RootElement.GetProperty("t").GetString(), "key", StringComparison.Ordinal) && message.RootElement.TryGetProperty(field, out var value))
            {
                values.Add(value.GetString());
            }
        }

        return values;
    }
}
