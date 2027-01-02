using System.Runtime.InteropServices;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>One running process of this user. The start time tells it apart from a later process under the same id.</summary>
/// <param name="Pid">The process id.</param>
/// <param name="ParentPid">The parent's process id.</param>
/// <param name="Started">The start time, in the unit its reader uses; only ever compared for equality.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct SessionProcess(int Pid, int ParentPid, long Started);
