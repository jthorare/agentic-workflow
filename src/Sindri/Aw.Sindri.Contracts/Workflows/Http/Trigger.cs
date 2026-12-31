namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>
/// Something that asks an instance to change (spec §5.2, §5.4), identified as 'wf:{instance}:{<c>KeyPart</c>}'
/// in its ledger events. Commands are Updates through the API's chain with a nonce; system triggers carry 'service:&lt;name&gt;' and their
/// own ids. Every trigger kind is a sealed subtype.
/// </summary>
/// <param name="Actor">Who fired it: the caller of a command ('human:cli', 'session:…'), or 'service:&lt;name&gt;' for a system trigger.</param>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(StepCompleted), "step-completed")]
[JsonDerivedType(typeof(StepFailed), "step-failed")]
[JsonDerivedType(typeof(WaitSatisfied), "wait-satisfied")]
[JsonDerivedType(typeof(CommandFired), "command")]
[JsonDerivedType(typeof(AnswerGiven), "answer")]
[JsonDerivedType(typeof(TakeoverRequested), "takeover")]
[JsonDerivedType(typeof(HandbackRequested), "handback")]
[JsonDerivedType(typeof(RewindRequested), "rewind")]
[JsonDerivedType(typeof(CancelRequested), "cancel")]
[JsonDerivedType(typeof(DeadlineFired), "deadline")]
[JsonDerivedType(typeof(RecipeWake), "recipe-wake")]
[JsonDerivedType(typeof(OutboxRefused), "outbox-refused")]
[JsonDerivedType(typeof(ChildChanged), "child")]
[JsonDerivedType(typeof(OpenRequested), "open-request")]
[JsonDerivedType(typeof(RuntimeUnavailable), "runtime-unavailable")]
[JsonDerivedType(typeof(LaunchRefused), "launch-refused")]
[JsonDerivedType(typeof(SessionLost), "session-lost")]
public abstract record Trigger(string Actor)
{
    public abstract string Name { get; }
    public abstract string KeyPart { get; }

    /// <inheritdoc />
    public override string ToString() => "Trigger(hidden)";
}
