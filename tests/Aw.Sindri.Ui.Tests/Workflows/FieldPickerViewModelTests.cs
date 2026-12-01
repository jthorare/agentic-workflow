using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Workflows;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>#3033: when "/" opens the field picker, how typing filters it, how Up and Down move through it and what picking a row writes in the field.</summary>
[Lane(TestLane.Unit)]
public sealed class FieldPickerViewModelTests
{
    private static FieldPickerViewModel Picker(bool bare = false, TaskCompletionSource? values = null)
    {
        FieldPickerRowViewModel[] rows =
        [
            new("start", "Manual", "trigger", "payload", "object?"),
            new("agent", "Check the repos", "agent", "summary", "string"),
            new("agent", "Check the repos", "agent", "drifted", "boolean"),
        ];
        return new FieldPickerViewModel { Bare = bare, Source = () => (rows, values?.Task ?? Task.CompletedTask) };
    }

    private static string[] Shown(FieldPickerViewModel picker) => [.. picker.Rows.Select(static r => r.Reference)];

    [Theory]
    [InlineData("/", 0, true)]
    [InlineData("  /", 2, true)]
    [InlineData("{{/", 2, true)]
    [InlineData("{{ /", 3, true)]
    [InlineData("Look at {{/", 10, true)]
    [InlineData("{{x}} and {{/", 12, true)]
    [InlineData("{{/}}", 2, true)]
    [InlineData("https:/", 6, false)]
    [InlineData("owner/", 5, false)]
    [InlineData("a /", 2, true)]
    [InlineData("Summarize /", 10, true)]
    [InlineData("Summarize /  ", 10, true)]
    [InlineData("line one\n/", 9, true)]
    [InlineData("Summarize / this", 10, false)]
    [InlineData("a/", 1, false)]
    [InlineData("see https://x.io /", 17, true)]
    [InlineData("https://x.io/", 12, false)]
    [InlineData("owner/repo", 5, false)]
    [InlineData("/x", 0, false)]
    [InlineData("{{x}} /", 6, true)]
    [InlineData("{{x}}/", 5, false)]
    public void The_slash_opens_at_a_field_start_after_whitespace_or_after_two_braces(string text, int slashAt, bool opens) =>
        Assert.Equal(opens, FieldPickerViewModel.Opens(text, slashAt, bare: false));

    [Fact]
    public void Typing_a_slash_after_a_word_and_a_space_opens_the_picker_and_picking_replaces_it()
    {
        var picker = Picker();

        Assert.True(picker.TryOpen("Summarize /", 11));
        var edit = picker.Complete("Summarize /", 11);

        Assert.Equal("Summarize {{trigger.payload}}", edit?.Text);   // guard: the slash is replaced, not kept
    }

    [Fact]
    public void A_bare_field_takes_no_braces_so_only_an_empty_field_opens_it()
    {
        Assert.True(FieldPickerViewModel.Opens("/", 0, bare: true));
        Assert.False(FieldPickerViewModel.Opens("{{/", 2, bare: true));
    }

    [Fact]
    public void Typing_a_url_never_opens_the_picker()
    {
        var picker = Picker();

        Assert.False(picker.TryOpen("https:/", 7));
        Assert.False(picker.TryOpen("owner/", 6));
        Assert.False(picker.IsOpen);
    }

    [Fact]
    public void Opening_shows_every_row_with_the_first_selected()
    {
        var picker = Picker();

        Assert.True(picker.TryOpen("/", 1));

        Assert.True(picker.IsOpen);
        Assert.Equal(["trigger.payload", "agent.summary", "agent.drifted"], Shown(picker), StringComparer.Ordinal);
        Assert.Equal("trigger.payload", picker.Selected?.Reference);
        Assert.True(picker.Rows[0].IsSelected);
        Assert.False(picker.Rows[1].IsSelected);
    }

    [Fact]
    public async Task The_names_show_at_once_and_loading_ends_when_the_values_arrive()
    {
        var values = new TaskCompletionSource();
        var picker = Picker(values: values);

        _ = picker.TryOpen("/", 1);
        Assert.True(picker.IsLoading);
        Assert.Equal(3, picker.Rows.Count);

        values.SetResult();
        await picker.Filled;

        Assert.False(picker.IsLoading);
    }

    [Fact]
    public void Down_and_Up_move_the_selection_and_stop_at_the_ends()
    {
        var picker = Picker();
        _ = picker.TryOpen("/", 1);

        picker.Move(-1);
        Assert.Equal("trigger.payload", picker.Selected?.Reference);
        picker.Move(1);
        picker.Move(1);
        picker.Move(1);

        Assert.Equal("agent.drifted", picker.Selected?.Reference);
        Assert.True(picker.Rows[2].IsSelected);
        Assert.False(picker.Rows[0].IsSelected);
    }

    [Fact]
    public void A_click_selects_its_row_and_the_pick_writes_that_row()
    {
        var picker = Picker();
        _ = picker.TryOpen("/", 1);

        picker.Choose(picker.Rows[2]);

        Assert.Equal("agent.drifted", picker.Selected?.Reference);
        Assert.True(picker.Rows[2].IsSelected);
        Assert.False(picker.Rows[0].IsSelected);
        Assert.Equal("{{agent.drifted}}", picker.Complete("/", 1)?.Text);
    }

    [Fact]
    public void A_row_that_is_not_in_the_picker_is_not_chosen()
    {
        var picker = Picker();
        _ = picker.TryOpen("/", 1);

        picker.Choose(new FieldPickerRowViewModel("x", "X", "x", "y", "string"));

        Assert.Equal("trigger.payload", picker.Selected?.Reference);
    }

    [Fact]
    public void Typing_after_the_slash_filters_by_step_field_or_reference()
    {
        var picker = Picker();
        _ = picker.TryOpen("/", 1);

        picker.Track("/sum");
        Assert.Equal(["agent.summary"], Shown(picker), StringComparer.Ordinal);
        Assert.Equal("agent.summary", picker.Selected?.Reference);

        picker.Track("/CHECK");   // the step's title, any case
        Assert.Equal(["agent.summary", "agent.drifted"], Shown(picker), StringComparer.Ordinal);
    }

    [Fact]
    public void A_filter_that_matches_nothing_shows_the_empty_line_and_picks_nothing()
    {
        var picker = Picker();
        _ = picker.TryOpen("/", 1);

        picker.Track("/zzz");

        Assert.True(picker.IsEmpty);
        Assert.Null(picker.Selected);
        Assert.Null(picker.Complete("/zzz", 4));
    }

    [Fact]
    public void Deleting_the_slash_closes_the_picker()
    {
        var picker = Picker();
        _ = picker.TryOpen("/", 1);

        picker.Track(string.Empty);

        Assert.False(picker.IsOpen);
    }

    [Fact]
    public void Escape_closes_the_picker_and_a_second_escape_is_not_spent()
    {
        var picker = Picker();
        _ = picker.TryOpen("/", 1);

        Assert.True(picker.Close());
        Assert.False(picker.IsOpen);
        Assert.False(picker.Close());   // closed already: the sheet gets the key
    }

    [Theory]
    [InlineData("/", "{{trigger.payload}}")]
    [InlineData("/pay", "{{trigger.payload}}")]
    [InlineData("Look at {{/", "Look at {{trigger.payload}}")]
    [InlineData("{{x}} and {{/", "{{x}} and {{trigger.payload}}")]
    [InlineData("{{/}}", "{{trigger.payload}}")]
    [InlineData("{{ / }}", "{{ trigger.payload }}")]
    [InlineData("/pay tail", "{{trigger.payload}} tail")]
    public void Picking_writes_the_reference_and_finishes_it_instead_of_nesting_braces(string typed, string expected)
    {
        var picker = Picker();
        var slash = typed.IndexOf('/', StringComparison.Ordinal);
        Assert.True(picker.TryOpen(typed[..(slash + 1)], slash + 1));   // the slash as it was typed: the rest of the text came after it
        picker.Track(typed);

        var edit = picker.Complete(typed, slash + 1);

        Assert.Equal(expected, edit?.Text);
    }

    [Fact]
    public void The_caret_lands_after_the_reference_and_its_closing_braces()
    {
        var picker = Picker();
        _ = picker.TryOpen("{{/", 3);
        Assert.Equal("{{trigger.payload}}".Length, picker.Complete("{{/", 3)?.Caret);

        _ = picker.TryOpen("{{ / }}", 4);
        var edit = picker.Complete("{{ / }}", 4);
        Assert.Equal("{{ trigger.payload }}".Length, edit?.Caret);   // past the braces already there
    }

    [Fact]
    public void Picking_closes_the_picker()
    {
        var picker = Picker();
        _ = picker.TryOpen("/", 1);

        _ = picker.Complete("/", 1);

        Assert.False(picker.IsOpen);
    }

    [Fact]
    public void A_bare_field_gets_the_reference_without_braces()
    {
        var picker = Picker(bare: true);
        _ = picker.TryOpen("/", 1);
        picker.Move(2);

        Assert.Equal("agent.drifted", picker.Complete("/", 1)?.Text);
    }

    [Fact]
    public void A_fix_opens_the_picker_at_the_caret_and_picking_inserts_there()
    {
        var picker = Picker();
        picker.Move(1);   // closed: nothing moves

        Assert.True(picker.OpenAtCaret());
        picker.Move(1);
        var edit = picker.Complete("Check  more", 6);

        Assert.Equal("Check {{agent.summary}} more", edit?.Text);
        Assert.Equal("Check {{agent.summary}}".Length, edit?.Caret);
    }

    [Fact]
    public void Typing_after_the_fix_opened_the_picker_closes_it()
    {
        var picker = Picker();
        Assert.True(picker.OpenAtCaret());
        const string Typed = "Summarize the last day's commits";

        picker.Track(Typed);

        Assert.False(picker.IsOpen);
        Assert.Null(picker.Complete(Typed, Typed.Length));   // nothing is inserted
    }

    [Fact]
    public void A_pick_with_no_slash_after_text_adds_a_space_first()
    {
        var picker = Picker();
        Assert.True(picker.OpenAtCaret());

        var edit = picker.Complete("What changed today?", 19);

        Assert.Equal("What changed today? {{trigger.payload}}", edit?.Text);
        Assert.Equal("What changed today? {{trigger.payload}}".Length, edit?.Caret);
    }

    [Theory]
    [InlineData("What changed today? ", 20, "What changed today? {{trigger.payload}}")]
    [InlineData("Line one\n", 9, "Line one\n{{trigger.payload}}")]
    [InlineData("", 0, "{{trigger.payload}}")]
    public void A_pick_with_no_slash_adds_no_space_after_whitespace_or_in_an_empty_field(string text, int caret, string expected)
    {
        var picker = Picker();
        Assert.True(picker.OpenAtCaret());

        Assert.Equal(expected, picker.Complete(text, caret)?.Text);
    }

    [Fact]
    public void A_picker_with_no_rows_opens_and_says_so()
    {
        var picker = new FieldPickerViewModel { Source = static () => ([], Task.CompletedTask) };

        Assert.True(picker.TryOpen("/", 1));

        Assert.True(picker.IsEmpty);
    }
}
