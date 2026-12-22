using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Tests.Rules;

public sealed class AuthorizedKeysEditTests
{
    private const string Blob = "AAAAC3NzaC1lZDI1NTE5AAAAIPhoneKeyBlobForTests0123456789abcdef000";
    private const string Line = "ssh-ed25519 " + Blob;
    private const string Mine = Line + " sindri-phone:laptop";
    private const string Other = "ssh-rsa AAAAB3NzaC1yc2EotherPerson person@host";

    [Fact, Trait("Lane", "unit")]
    public void Adding_to_a_missing_file_makes_a_file_of_one_line()
    {
        var change = AuthorizedKeysEdit.Add(existingFileText: null, Line, "laptop").Value;

        Assert.Equal(Mine + "\n", change.Text);
        Assert.Equal(AuthorizedKeysOutcome.Added, change.Outcome);
    }

    [Fact, Trait("Lane", "unit")]
    public void Adding_to_an_empty_file_makes_a_file_of_one_line() =>
        Assert.Equal(Mine + "\n", AuthorizedKeysEdit.Add(string.Empty, Line, "laptop").Value.Text);

    [Fact, Trait("Lane", "unit")]
    public void Adding_keeps_every_existing_line_and_comment_and_adds_the_line_last()
    {
        var existing = "# my keys\n" + Other + "\n\n";

        var change = AuthorizedKeysEdit.Add(existing, Line, "laptop").Value;

        Assert.Equal(existing + Mine + "\n", change.Text);
    }

    [Fact, Trait("Lane", "unit")]
    public void Adding_to_a_file_with_no_final_newline_adds_one_first()
    {
        var change = AuthorizedKeysEdit.Add(Other, Line, "laptop").Value;

        Assert.Equal(Other + "\n" + Mine + "\n", change.Text);
    }

    [Fact, Trait("Lane", "unit")]
    public void Adding_to_a_file_with_windows_line_ends_uses_them()
    {
        var change = AuthorizedKeysEdit.Add(Other + "\r\n", Line, "laptop").Value;

        Assert.Equal(Other + "\r\n" + Mine + "\r\n", change.Text);
    }

    [Fact, Trait("Lane", "unit")]
    public void Adding_twice_changes_nothing_the_second_time()
    {
        var once = AuthorizedKeysEdit.Add(existingFileText: null, Line, "laptop").Value.Text;

        var twice = AuthorizedKeysEdit.Add(once, Line, "laptop").Value;

        Assert.Equal(once, twice.Text);
        Assert.Equal(AuthorizedKeysOutcome.AlreadyPresent, twice.Outcome);
        Assert.False(twice.Changed);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_key_the_person_added_by_hand_is_left_alone_and_reported_as_already_authorized()
    {
        var change = AuthorizedKeysEdit.Add(Line + " joi@phone\n", Line, "laptop").Value;

        Assert.Equal(Line + " joi@phone\n", change.Text);
        Assert.Equal(AuthorizedKeysOutcome.AlreadyAuthorized, change.Outcome);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_key_with_options_in_front_counts_as_present()
    {
        var existing = "no-pty,command=\"/bin/true\" " + Line + " sindri-phone:laptop\n";

        Assert.Equal(AuthorizedKeysOutcome.AlreadyPresent, AuthorizedKeysEdit.Add(existing, Line, "laptop").Value.Outcome);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("")]
    [InlineData("ssh-ed25519")]
    [InlineData("ssh-ed25519 not base64 !!")]
    [InlineData("ssh-ed25519 AAAA\nssh-rsa BBBB")]
    public void A_key_line_that_is_not_algorithm_and_blob_is_refused(string line)
    {
        var change = AuthorizedKeysEdit.Add(existingFileText: null, line, "laptop");

        Assert.True(change.IsError);
        Assert.Equal(RemoteLinkErrors.KeyLineInvalid.Code, change.Error.Code);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("")]
    [InlineData("a b")]
    [InlineData("a;b")]
    [InlineData("a'b")]
    public void A_marker_with_anything_but_letters_digits_and_hyphens_is_refused(string marker) =>
        Assert.True(AuthorizedKeysEdit.Add(existingFileText: null, Line, marker).IsError);

    [Fact, Trait("Lane", "unit")]
    public void Removing_takes_out_only_the_line_with_the_marker()
    {
        var existing = Other + "\n" + Mine + "\n# tail\n";

        var change = AuthorizedKeysEdit.Remove(existing, "laptop").Value;

        Assert.Equal(Other + "\n# tail\n", change.Text);
        Assert.Equal(AuthorizedKeysOutcome.Removed, change.Outcome);
    }

    [Fact, Trait("Lane", "unit")]
    public void Removing_leaves_a_line_of_another_computer_of_the_same_phone()
    {
        var desk = Line + " sindri-phone:desk\n";

        var change = AuthorizedKeysEdit.Remove(Mine + "\n" + desk, "laptop").Value;

        Assert.Equal(desk, change.Text);
    }

    [Fact, Trait("Lane", "unit")]
    public void Removing_does_not_match_a_marker_that_only_starts_the_same()
    {
        var existing = Line + " sindri-phone:laptop-2\n";

        var change = AuthorizedKeysEdit.Remove(existing, "laptop").Value;

        Assert.Equal(existing, change.Text);
        Assert.Equal(AuthorizedKeysOutcome.NothingToRemove, change.Outcome);
    }

    [Fact, Trait("Lane", "unit")]
    public void Removing_from_an_empty_file_has_nothing_to_remove() =>
        Assert.Equal(AuthorizedKeysOutcome.NothingToRemove, AuthorizedKeysEdit.Remove(string.Empty, "laptop").Value.Outcome);

    [Fact, Trait("Lane", "unit")]
    public void Removing_keeps_windows_line_ends_and_a_missing_final_newline()
    {
        var existing = Other + "\r\n" + Mine;

        var change = AuthorizedKeysEdit.Remove(existing, "laptop").Value;

        Assert.Equal(Other + "\r\n", change.Text);
    }

    [Fact, Trait("Lane", "unit")]
    public void Adding_then_removing_gives_back_the_file_that_was_there()
    {
        var existing = "# keys\n" + Other + "\n";

        var added = AuthorizedKeysEdit.Add(existing, Line, "laptop").Value.Text;

        Assert.Equal(existing, AuthorizedKeysEdit.Remove(added, "laptop").Value.Text);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_remote_install_command_carries_the_line_and_reads_back_to_it()
    {
        var command = AuthorizedKeysCommands.Install(Mine).Value;

        Assert.Equal(Mine, AuthorizedKeysCommands.ReadInstall(command));
        Assert.Null(AuthorizedKeysCommands.ReadRemove(command));
    }

    [Fact, Trait("Lane", "unit")]
    public void The_remote_remove_command_carries_the_line_and_reads_back_to_it()
    {
        var command = AuthorizedKeysCommands.Remove(Mine).Value;

        Assert.Equal(Mine, AuthorizedKeysCommands.ReadRemove(command));
        Assert.Null(AuthorizedKeysCommands.ReadInstall(command));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("a'; rm x; '")]
    [InlineData("a b")]
    [InlineData("")]
    public void A_remote_command_is_never_built_from_a_marker_that_could_break_out_of_its_quotes(string marker) =>
        Assert.True(AuthorizedKeysCommands.Remove($"ssh-ed25519 AAAA sindri-phone:{marker}").IsError);

    [Fact, Trait("Lane", "unit")]
    public void A_remote_install_command_is_never_built_from_a_line_with_a_quote_or_a_second_line() =>
        Assert.All(["ssh-ed25519 AAAA sindri-phone:a'b", Mine + "\nssh-rsa BBBB", "ssh-ed25519 AAAA x sindri-phone:a"], static line => Assert.True(AuthorizedKeysCommands.Install(line).IsError));

    [Theory, Trait("Lane", "unit")]
    [InlineData(0, "added", true)]
    [InlineData(0, "present", true)]
    [InlineData(1, "added", false)]
    [InlineData(0, "", false)]
    public void An_install_counts_only_on_exit_0_with_added_or_present(int exit, string stdout, bool expected) =>
        Assert.Equal(expected, AuthorizedKeysCommands.Installed(new SshRun(exit, stdout, string.Empty)));

    [Theory, Trait("Lane", "unit")]
    [InlineData(0, "removed", true)]
    [InlineData(0, "none", false)]
    [InlineData(1, "removed", false)]
    [InlineData(0, "", false)]
    public void A_remove_counts_only_on_exit_0_with_removed(int exit, string stdout, bool expected) =>
        Assert.Equal(expected, AuthorizedKeysCommands.Removed(new SshRun(exit, stdout, string.Empty)));
}
