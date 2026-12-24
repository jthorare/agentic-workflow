using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>SND-TRIAGE-001: a high-risk question (a push, merge, deploy, delete or extra usage) is for a person or an agent session to answer; the triage workflow holds it and neither it nor a service answers it (Boards PR 7, REQ-11).</summary>
    public static readonly ErrorDefinition TriageHighRisk = new("SND-TRIAGE-001", ErrorKind.Forbidden, "That question is high-risk: only a person or an agent session answers it");

    /// <summary>SND-TRIAGE-002: the question was answered already, so it can't be reopened for triage (Boards PR 7).</summary>
    public static readonly ErrorDefinition TriageSettled = new("SND-TRIAGE-002", ErrorKind.Conflict, "That question was answered, so triage can't reopen it");

    /// <summary>SND-TRIAGE-003: the question is open for triage already, so there is nothing to reopen (Boards PR 7).</summary>
    public static readonly ErrorDefinition TriageNotHeld = new("SND-TRIAGE-003", ErrorKind.Conflict, "Only a held question can be reopened for triage");

    /// <summary>SND-TRIAGE-004: no triage row has that key (Boards PR 7).</summary>
    public static readonly ErrorDefinition TriageNotFound = new("SND-TRIAGE-004", ErrorKind.NotFound, "No such question in the triage view");
}
