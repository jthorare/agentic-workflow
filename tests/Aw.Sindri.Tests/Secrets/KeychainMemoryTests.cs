using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Secrets;
using Aw.Sindri.Infrastructure.Connections;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Secrets;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Connections;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Secrets;

/// <summary>PointerSecrets with a clock (#5742): the keychain is asked once a minute for each entry, and again at once after a write, a delete or a refused token.</summary>
[Lane(TestLane.Unit)]
public sealed class KeychainMemoryTests
{
    private const string Service = "sindri-connection";
    private const string Account = "github.personal";
    private static readonly SecretPointer _pointer = SecretPointer.Parse($"keychain:{Service}/{Account}").Value;

    private static readonly HashSet<string> _readVerbs = new(StringComparer.Ordinal) { "find-generic-password", "lookup" };

    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly Dictionary<string, string> _keychain = new(StringComparer.Ordinal) { [Account] = "first-value" };
    private readonly FakeToolRunner _runner;
    private readonly PointerSecrets _secrets;
    private ToolRun? _broken;
    private Action? _duringRead;

    public KeychainMemoryTests()
    {
        _runner = new FakeToolRunner(Mac);
        _secrets = On(KeychainPlatform.MacOS);
    }

    private int Reads => _runner.Calls.Count(static c => _readVerbs.Contains(c.Arguments[0]));

    // The macOS keychain by account: `find-generic-password`, `delete-generic-password` and the `add-generic-password` line of `security -i`.
    private ToolRun Mac(string tool, IReadOnlyList<string> arguments)
    {
        if (_broken is { } broken)
        {
            return broken;
        }

        switch (arguments[0])
        {
            case "-i":
                var words = _runner.Inputs[^1]!.Trim().Split(' ');   // why: the writer always gives `security -i` its line on standard input
                _keychain[words[5]] = words[7];
                return new ToolRun(ToolOutcome.Exited, 0, string.Empty);
            case "delete-generic-password":
                return new ToolRun(ToolOutcome.Exited, _keychain.Remove(arguments[4]) ? 0 : 44, string.Empty);
            default:
                var answer = _keychain.TryGetValue(arguments[4], out var value) ? new ToolRun(ToolOutcome.Exited, 0, value + "\n") : new ToolRun(ToolOutcome.Exited, 44, string.Empty);
                _duringRead?.Invoke();
                return answer;
        }
    }

    private PointerSecrets On(KeychainPlatform platform) => new(static _ => null, _runner, platform, _clock);

    private KeychainSecretWriter Writer() => new(_runner, new FakeSindriHome(Path.Combine(Path.GetTempPath(), "aw-keychain-memory-unused")), KeychainPlatform.MacOS, _secrets);

    private string Read() => _secrets.Resolve(_pointer).Value;

    [Fact]
    public void Repeated_reads_within_a_minute_ask_the_keychain_once()
    {
        for (var read = 0; read < 24; read++)
        {
            Assert.Equal("first-value", Read());
            _clock.Advance(TimeSpan.FromSeconds(2));
        }

        Assert.Equal(1, Reads);
    }

    [Fact]
    public void After_a_minute_the_keychain_is_asked_again()
    {
        _ = Read();
        _keychain[Account] = "changed-outside";
        _clock.Advance(KeychainMemory.FoundFor - TimeSpan.FromTicks(1));
        Assert.Equal("first-value", Read());

        _clock.Advance(TimeSpan.FromTicks(1));

        Assert.Equal("changed-outside", Read());
        Assert.Equal(2, Reads);
    }

    [Fact]
    public void Each_entry_has_its_own_answer()
    {
        _keychain["linear.work"] = "other-value";

        Assert.Equal("first-value", Read());
        Assert.Equal("other-value", _secrets.Resolve(SecretPointer.Parse($"keychain:{Service}/linear.work").Value).Value);
    }

    [Fact]
    public void An_entry_that_is_not_there_is_asked_for_again_after_ten_seconds()
    {
        _keychain.Clear();
        Assert.True(_secrets.Resolve(_pointer).IsError);
        Assert.True(_secrets.Resolve(_pointer).IsError);
        Assert.Equal(1, Reads);

        _keychain[Account] = "added-outside";
        _clock.Advance(KeychainMemory.MissingFor);

        Assert.Equal("added-outside", Read());
    }

    [Theory]
    [InlineData("timed out")]
    [InlineData("locked")]
    [InlineData("no tool")]
    public void A_keychain_that_could_not_answer_is_asked_again_at_once(string how)
    {
        _broken = how switch
        {
            "timed out" => new ToolRun(ToolOutcome.TimedOut, 0, string.Empty),
            "locked" => new ToolRun(ToolOutcome.Exited, 36, string.Empty),
            _ => ToolRun.Missing,
        };
        Assert.True(_secrets.Resolve(_pointer).IsError);

        _broken = null;

        Assert.Equal("first-value", Read());
    }

    [Fact]
    public void On_Linux_exit_1_is_asked_again_because_it_is_also_a_locked_keyring()
    {
        var linux = On(KeychainPlatform.Linux);
        _broken = new ToolRun(ToolOutcome.Exited, 1, string.Empty);

        _ = linux.Resolve(_pointer);
        _ = linux.Resolve(_pointer);

        Assert.Equal(2, Reads);
    }

    [Fact]
    public void A_stored_secret_is_read_at_once()
    {
        _ = Read();

        Assert.True(Writer().Store(Service, Account, "second-value").IsSuccess);
        Assert.Equal("second-value", Read());

        Assert.True(Writer().StoreInKeychain(Service, Account, "third-value").IsSuccess);
        Assert.Equal("third-value", Read());
    }

    [Fact]
    public void A_deleted_secret_is_gone_at_once()
    {
        _ = Read();

        Assert.True(Writer().DeleteFromKeychain(Service, Account).IsSuccess);

        Assert.True(_secrets.Resolve(_pointer).IsError);
    }

    [Fact]
    public void A_connections_new_tokens_and_its_deletion_are_seen_at_once()
    {
        var connections = new KeychainConnectionSecrets(Writer(), _secrets, _runner, KeychainPlatform.MacOS);
        var name = ConnectionSamples.Name("github", "personal");
        var old = new TokenSet("access-1", "refresh-1", KnownInstants.Epoch);
        var refreshed = new TokenSet("access-2", "refresh-2", KnownInstants.Epoch);
        var pointer = connections.Store(name, old).Value;
        Assert.Equal(old, connections.Read(pointer).Value);

        _ = connections.Store(name, refreshed);
        Assert.Equal(refreshed, connections.Read(pointer).Value);

        Assert.True(connections.Delete(pointer).IsSuccess);
        Assert.True(connections.Read(pointer).IsError);
    }

    [Fact]
    public void An_answer_read_before_a_write_is_not_kept_after_it()
    {
        _duringRead = () =>
        {
            _duringRead = null;
            _keychain[Account] = "written-meanwhile";
            _secrets.Forget();
        };

        Assert.Equal("first-value", Read());
        Assert.Equal("written-meanwhile", Read());
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "rotated-outside")]
    [InlineData(HttpStatusCode.Forbidden, "first-value")]
    [InlineData(HttpStatusCode.OK, "first-value")]
    public async Task Only_a_401_makes_the_next_request_read_the_token_again(HttpStatusCode status, string next)
    {
        _ = Read();
        _keychain[Account] = "rotated-outside";
        using var http = new HttpClient(new TokenRefusalHandler(_secrets, new ScriptedStatus(status)));

        using var response = await http.GetAsync(new Uri("https://api.example.test/user"), TestContext.Current.CancellationToken);

        Assert.Equal(status, response.StatusCode);
        Assert.Equal(next, Read());
    }

    private sealed class ScriptedStatus(HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(new HttpResponseMessage(status));
    }
}
