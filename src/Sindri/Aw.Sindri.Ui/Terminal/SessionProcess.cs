namespace Aw.Sindri.Ui.Terminal;

/// <summary>The process a person saw on a session: Stop names it, and the server refuses any other (#3023).</summary>
internal sealed record SessionProcess(int Pid, long StartTicks);
