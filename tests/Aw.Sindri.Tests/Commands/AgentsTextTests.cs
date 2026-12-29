using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.GetSession;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Tests.ListSessions;
using Aw.Sindri.Tests.Sessions;

namespace Aw.Sindri.Tests.Commands;

/// <summary>A folder's name can hold a newline or an escape; 'sindri agents show' keeps it on its own line.</summary>
public sealed class AgentsTextTests
{
    [Fact, Trait("Lane", "unit")]
    public void A_control_character_in_a_folder_name_adds_no_line()
    {
        var s = SessionsRig.Claude();
        var row = new SessionRow($"{s.Ref}", s.Ref.Provider, "Claude Code", s.Ref.Id, s.IdKnown, s.State, Asking: null,
            StateSource.Hook, Estimated: false, s.Repo, Worktree: null, new SessionHostRow(s.Host.Kind, s.Host.Label, SocketKind: null, AttachedClients: null, Terminal: null), Lane: null, s.LaunchId, s.StartedAt, s.Since, SessionFocus.Pending);

        var text = AgentsText.Render(new SessionView(row, "/work/a\nstate:    b\rc\u001bd", StateHistory: null, SessionData.T0));

        var line = Assert.Single(text.ReplaceLineEndings("\n").Split('\n'), static l => l.StartsWith("cwd:", StringComparison.Ordinal));
        Assert.Equal("cwd:      /work/a state:    b c d", line, StringComparer.Ordinal);
    }
}
