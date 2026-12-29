using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.Commands;
using Aw.Meta.Core.Ports;
using Aw.Meta.Infrastructure.Files;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.Adapters;

/// <summary>MacProcessLocations through a fake command runner, so it runs on any OS.</summary>
public sealed class MacProcessLocationsTests
{
    // init(1) > launcher(100) > wrapper shell(200) > aw-meta(300, the scanner); unrelated: dotnet(400), a sibling sh(500) of the wrapper's child
    private const string Lsof =
        "p100\nR1\ncinit-wrapper\nfcwd\nn/\n"
        + "p200\nR100\ncbash\nfcwd\nn/work/repo\n"
        + "p300\nR200\ncaw-meta\nfcwd\nn/work/repo\nf3\nn/work/repo/log\n"
        + "p400\nR1\ncdotnet\nfcwd\nn/work/repo\n"
        + "p500\nR1\ncsh\nfcwd\nn/\n";

    private static readonly string[] _asked = ["/work/repo"];

    private static MacProcessLocations Make(InMemoryCommandRunner runner, int self = 300) =>
        new(new MacHostReader("/state", runner, MacToolPaths.Default, _ => 0), self);

    [Fact, Trait("Lane", "unit")]
    public async Task Every_process_lsof_lists_comes_back_with_its_command_and_paths()
    {
        var locations = await Make(new InMemoryCommandRunner().When("lsof", Lsof)).Locations(["/work/repo", "/work/repo/log"], TestContext.Current.CancellationToken);

        var scanner = Assert.Single(locations.Value, p => p.Pid == 300);
        Assert.Equal("aw-meta", scanner.Command);
        Assert.Equal(["/work/repo", "/work/repo/log"], scanner.Paths);
        Assert.Equal(5, locations.Value.Count);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_listing_far_over_the_cap_is_read_because_paths_outside_the_asked_directories_are_not_kept()
    {
        var elsewhere = "f7\nn/usr/lib/" + new string('x', 1000) + "\n";
        var output = Lsof + "p600\nR1\ncwatcher\n" + string.Concat(Enumerable.Repeat(elsewhere, (MacTools.OutputCharacterCap / elsewhere.Length) + 1)) + "f8\nn/work/repo/a\n";

        var locations = await Make(new InMemoryCommandRunner().When("lsof", output)).Locations(_asked, TestContext.Current.CancellationToken);

        Assert.True(locations.IsSuccess, locations.IsError ? locations.Error.Message : string.Empty);
        Assert.Equal(["/work/repo/a"], Assert.Single(locations.Value, p => p.Pid == 600).Paths);
        Assert.Empty(Assert.Single(locations.Value, p => p.Pid == 100).Paths);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task One_path_is_kept_for_each_process_and_asked_directory_so_a_watcher_of_a_whole_tree_stays_small()
    {
        var output = "p300\nR1\ncaw-meta\nfcwd\nn/\n"
            + "p600\nR1\ncwatcher\nf1\nn/a/one\nf2\nn/a/two\nf3\nn/a/inner/three\nf4\nn/a/inner/four\nf5\nn/b\nf6\nn/bee\n"
            + "p700\nR1\ncwatcher\nf1\nn/a/two\n";

        var locations = await Make(new InMemoryCommandRunner().When("lsof", output)).Locations(["/a", "/a/inner", "/b"], TestContext.Current.CancellationToken);

        Assert.Equal(["/a/one", "/a/inner/three", "/b"], Assert.Single(locations.Value, p => p.Pid == 600).Paths);
        Assert.Equal(["/a/two"], Assert.Single(locations.Value, p => p.Pid == 700).Paths);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_scanning_process_and_every_ancestor_up_to_init_are_invokers_and_nothing_else_is()
    {
        var locations = await Make(new InMemoryCommandRunner().When("lsof", Lsof)).Locations(_asked, TestContext.Current.CancellationToken);

        Assert.Equal([100, 200, 300], [.. locations.Value.Where(p => p.IsInvoker).Select(p => p.Pid).Order()]);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_parent_loop_in_the_output_ends_the_walk()
    {
        var runner = new InMemoryCommandRunner().When("lsof", "p300\nR200\ncaw-meta\nfcwd\nn/\np200\nR300\ncbash\nfcwd\nn/\n");

        var locations = await Make(runner).Locations(_asked, TestContext.Current.CancellationToken);

        Assert.Equal([200, 300], [.. locations.Value.Where(p => p.IsInvoker).Select(p => p.Pid).Order()]);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Lsof_runs_by_its_absolute_path_with_the_tool_timeout_and_output_cap()
    {
        var runner = new InMemoryCommandRunner().When("lsof", Lsof);

        _ = await Make(runner).Locations(_asked, TestContext.Current.CancellationToken);

        var request = Assert.Single(runner.Requests);
        Assert.Equal(["/usr/sbin/lsof", "-w", "-n", "-F", "pcnRt"], request.Argv);
        Assert.Equal((TimeSpan.FromSeconds(15), MacTools.OutputCharacterCap), (request.Timeout, request.TailCharacters));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_lsof_that_cannot_run_or_lists_nothing_is_AW_META_010_so_a_caller_fails_closed()
    {
        var missing = await Make(new InMemoryCommandRunner()).Locations(_asked, TestContext.Current.CancellationToken);
        var failed = await Make(new InMemoryCommandRunner().When("lsof", "", exitCode: 1)).Locations(_asked, TestContext.Current.CancellationToken);
        var empty = await Make(new InMemoryCommandRunner().When("lsof", "")).Locations(_asked, TestContext.Current.CancellationToken);

        foreach (var error in new[] { missing.Error, failed.Error, empty.Error })
        {
            Assert.Equal(MetaErrors.HostUnreadable.Code, error.Code);
            Assert.Contains("unavailable on macOS", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_lsof_whose_kept_output_reaches_the_cap_is_AW_META_010_not_a_partial_process_list()
    {
        var full = Lsof + "p600\nR1\nc" + new string('x', MacTools.OutputCharacterCap) + "\n";
        var locations = await Make(new InMemoryCommandRunner().When("lsof", full)).Locations(_asked, TestContext.Current.CancellationToken);

        Assert.True(locations.IsError);
        Assert.Equal(MetaErrors.HostUnreadable.Code, locations.Error.Code);
        Assert.Contains("unavailable on macOS: lsof output over the cap", locations.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_lsof_that_exits_1_with_a_full_listing_and_no_message_is_usable_because_it_could_not_read_some_files()
    {
        var runner = new InMemoryCommandRunner().When("lsof", _ => new CommandResult(1, Lsof, string.Empty, TimedOut: false));

        var locations = await Make(runner).Locations(_asked, TestContext.Current.CancellationToken);

        Assert.True(locations.IsSuccess);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_lsof_that_exits_1_with_a_message_failed_whatever_it_listed()
    {
        var runner = new InMemoryCommandRunner().When("lsof", _ => new CommandResult(1, Lsof, "lsof: no more memory", TimedOut: false));

        var locations = await Make(runner).Locations(_asked, TestContext.Current.CancellationToken);

        Assert.Contains("no more memory", locations.Error.Message, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("p100\nR1\ncinit\nfcwd\nn/\n", false, "did not list the scanning process")]
    [InlineData("p300\nR1\ncaw-meta\nfcwd\nn/work/re", false, "ends inside a line")]
    [InlineData("p300\nR1\ncaw-meta\nfcwd\nn/\n", true, "was cut off")]
    public async Task A_listing_that_is_not_whole_is_AW_META_010(string output, bool cut, string reason)
    {
        var runner = new InMemoryCommandRunner().When("lsof", _ => new CommandResult(0, output, string.Empty, TimedOut: false) { StdoutCut = cut });

        var locations = await Make(runner).Locations(_asked, TestContext.Current.CancellationToken);

        Assert.Equal(MetaErrors.HostUnreadable.Code, locations.Error.Code);
        Assert.Contains(reason, locations.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_lsof_that_exits_2_with_output_is_still_AW_META_010()
    {
        var locations = await Make(new InMemoryCommandRunner().When("lsof", Lsof, exitCode: 2)).Locations(_asked, TestContext.Current.CancellationToken);

        Assert.True(locations.IsError);
    }

    // One process that holds one file; the name is written as lsof prints it.
    private static string Holding(string name, string fd = "cwd", string type = "DIR") =>
        "p300\nR1\ncaw-meta\nfcwd\ntDIR\nn/\np600\nR1\ncsh\nf" + fd + "\nt" + type + "\nn" + name + "\n";

    private static async Task<Result<IReadOnlyList<ProcessLocation>>> Scan(string output, string asked) =>
        await Make(new InMemoryCommandRunner().When("lsof", output)).Locations([asked], TestContext.Current.CancellationToken);

    // As lsof 4.91 prints them: backslash, line break and tab as C escapes, DEL and every byte it can't print as \xhh (all of é under LC_ALL=C).
    [Theory, Trait("Lane", "unit")]
    [InlineData(@"/w/back\\slash", "/w/back\\slash")]
    [InlineData(@"/w/line\nbreak", "/w/line\nbreak")]
    [InlineData(@"/w/a\tb\rc\bd\fe", "/w/a\tb\rc\bd\fe")]
    [InlineData(@"/w/del\x7fx", "/w/del\u007fx")]
    [InlineData(@"/w/caf\xc3\xa9", "/w/caf\u00e9")]
    [InlineData(@"/w/zero\xe2\x80\x8bwidth", "/w/zero\u200bwidth")]
    [InlineData("/w/car^et", "/w/car^et")]
    public async Task A_name_lsof_escapes_is_found_in_its_directory(string printed, string asked)
    {
        var scan = await Scan(Holding(printed + "/file"), asked);

        Assert.True(scan.IsSuccess, scan.IsError ? scan.Error.Message : string.Empty);
        var path = Assert.Single(Assert.Single(scan.Value, p => p.Pid == 600).Paths);
        Assert.Equal(asked + "/file", path);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(@"/w/what\q")]
    [InlineData(@"/w/ends\")]
    [InlineData(@"/w/short\x4")]
    [InlineData(@"/w/not-utf8\xff")]
    public async Task A_name_that_can_not_be_decoded_is_AW_META_010(string printed)
    {
        var scan = await Scan(Holding(printed), "/w");

        Assert.Equal(MetaErrors.HostUnreadable.Code, scan.Error.Code);
        Assert.Contains("can't be decoded", scan.Error.Message, StringComparison.Ordinal);
    }

    // lsof prints other control characters as ^A, which a name holding those two characters prints too. Outside ASCII a disk can keep a
    // letter and its accent apart where git writes one, and aw-meta (invariant globalization) can't compare the two.
    [Theory, Trait("Lane", "unit")]
    [InlineData("/w/trees/k1", true)]
    [InlineData("/w/a b^c\\d\ne", true)]
    [InlineData("/w/ctl\u0001x", false)]
    [InlineData("/w/caf\u00e9", false)]
    [InlineData("/w/cafe\u0301", false)]
    public void Only_a_plain_path_can_be_matched_to_what_lsof_prints(string directory, bool tells) =>
        Assert.Equal(tells, Make(new InMemoryCommandRunner()).CanTell(directory));

    [Theory, Trait("Lane", "unit")]
    [InlineData("cwd", "DIR", "vnode info error: Operation not permitted")]
    [InlineData("cwd", "", "(revoked)")]
    [InlineData("txt", "", "(revoked)")]
    [InlineData("txt", "", "vnode: FD unavailable")]
    [InlineData("cwd", "", "vnode: process unavailable")]
    [InlineData("3", "", "something lsof could not name")]
    [InlineData("cwd", "DIR", "")]
    [InlineData("rtd", "", "")]
    [InlineData("txt", "REG", "")]
    [InlineData("twd", "", "")]
    [InlineData("3", "REG", "")]
    [InlineData("3", "DIR", "")]
    [InlineData("3", "PIPE", "pipe info error: Bad file descriptor")]
    public async Task A_name_that_should_be_a_path_and_is_not_is_AW_META_010(string fd, string type, string name)
    {
        var scan = await Scan(Holding(name, fd, type), "/w");

        Assert.Equal(MetaErrors.HostUnreadable.Code, scan.Error.Code);
        Assert.Contains("not a path", scan.Error.Message, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("3", "IPv4", "127.0.0.1:80")]
    [InlineData("3", "unix", "->0x1234")]
    [InlineData("3", "PIPE", "")]
    [InlineData("3", "", "")]
    [InlineData("3", "KQUEUE", "count=0, state=0x1")]
    [InlineData("3", "CHAN", "flowsw")]
    // a process whose terminal is gone, and a file closed while lsof read it: neither holds a file in a tree
    [InlineData("0", "", "(revoked)")]
    [InlineData("2", "", "(revoked)")]
    [InlineData("12", "", "vnode: FD unavailable")]
    [InlineData("12", "", "pipe: FD unavailable")]
    [InlineData("12", "", "socket: FD unavailable")]
    [InlineData("12", "", "kqueue: FD unavailable")]
    [InlineData("12", "", "vnode: process unavailable")]
    [InlineData("12", "", "socket: process unavailable")]
    public async Task What_sockets_pipes_and_queues_are_named_is_no_path_and_no_error(string fd, string type, string name)
    {
        var scan = await Scan(Holding(name, fd, type), "/w");

        Assert.True(scan.IsSuccess, scan.IsError ? scan.Error.Message : string.Empty);
        Assert.Empty(Assert.Single(scan.Value, p => p.Pid == 600).Paths);
    }

    private static InMemoryCommandRunner Scans(params string[] listings)
    {
        var at = 0;
        return new InMemoryCommandRunner().When("lsof", _ => new CommandResult(0, listings[Math.Min(at++, listings.Length - 1)], string.Empty, TimedOut: false));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("socket: Socket operation on non-socket")]
    [InlineData("two words: FD unavailable")]
    [InlineData("something lsof could not name")]
    public async Task Another_text_on_a_numbered_descriptor_without_a_type_is_scanned_again(string text)
    {
        var runner = Scans(Holding(text, "3", ""), Holding("/w/file", "3", "REG"));

        var scan = await Make(runner).Locations(["/w"], TestContext.Current.CancellationToken);

        Assert.True(scan.IsSuccess, scan.IsError ? scan.Error.Message : string.Empty);
        Assert.Equal(["/w/file"], Assert.Single(scan.Value, p => p.Pid == 600).Paths);
        Assert.Equal(2, runner.Requests.Count);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Three_scans_with_such_a_text_are_AW_META_010_naming_the_text_without_a_path()
    {
        var runner = Scans(Holding("can not stat /home/somebody/secret", "3", ""));

        var scan = await Make(runner).Locations(["/w"], TestContext.Current.CancellationToken);

        Assert.Equal(3, runner.Requests.Count);
        Assert.Equal(MetaErrors.HostUnreadable.Code, scan.Error.Code);
        Assert.Contains("not a path: \"can not stat ...\"", scan.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("somebody", scan.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_name_that_is_wrong_on_cwd_is_not_scanned_again()
    {
        var runner = Scans(Holding("(revoked)", "cwd", ""), Holding("/w/file"));

        var scan = await Make(runner).Locations(["/w"], TestContext.Current.CancellationToken);

        Assert.True(scan.IsError);
        _ = Assert.Single(runner.Requests);
    }

    // a process that ends during the scan: on a numbered descriptor that is skipped, on cwd and txt the next scan must answer
    [Theory, Trait("Lane", "unit")]
    [InlineData("cwd", "vnode: process unavailable")]
    [InlineData("txt", "vnode: FD unavailable")]
    // both seen on a busy Mac: lsof was refused by a process that was ending
    [InlineData("txt", "region info error: Operation not permitted")]
    [InlineData("err", "FD info error: Operation not permitted")]
    public async Task What_cwd_and_txt_could_not_give_is_scanned_again_and_never_skipped(string fd, string text)
    {
        var once = Scans(Holding(text, fd, ""), Holding("/w/file"));
        var always = Scans(Holding(text, fd, ""));

        var recovered = await Make(once).Locations(["/w"], TestContext.Current.CancellationToken);
        var refused = await Make(always).Locations(["/w"], TestContext.Current.CancellationToken);

        Assert.True(recovered.IsSuccess, recovered.IsError ? recovered.Error.Message : string.Empty);
        Assert.Equal(2, once.Requests.Count);
        Assert.Contains(text, refused.Error.Message, StringComparison.Ordinal);
        Assert.Equal(3, always.Requests.Count);
    }

    // with a type, such a text was once taken for a file's name and ended the sweep at once
    [Theory, Trait("Lane", "unit")]
    [InlineData("cwd", "DIR")]
    [InlineData("3", "REG")]
    [InlineData("3", "PIPE")]
    public async Task An_info_error_on_a_descriptor_with_a_type_is_scanned_again(string fd, string type)
    {
        var runner = Scans(Holding("pipe info error: Bad file descriptor", fd, type), Holding("/w/file"));

        var scan = await Make(runner).Locations(["/w"], TestContext.Current.CancellationToken);

        Assert.True(scan.IsSuccess, scan.IsError ? scan.Error.Message : string.Empty);
        Assert.Equal(["/w/file"], Assert.Single(scan.Value, p => p.Pid == 600).Paths);
        Assert.Equal(2, runner.Requests.Count);
    }
}
