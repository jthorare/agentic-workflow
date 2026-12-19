using System.Diagnostics;
using System.Text.Json;
using Aw.Judge.Core.Batching;
using Aw.Judge.Core.Evaluation;
using Aw.Judge.Core.Questions;
using Aw.Judge.Testing;
using Aw.Judge.Tests.CheckTraits;
using Aw.Judge.Tests.Questions;
using static Aw.Judge.Tests.Questions.QuestionRun;

namespace Aw.Judge.Tests.Replay;

/// <summary>
/// Replays a gate's fixture through the same path production uses (QuestionEvaluator with the question's PreRules and
/// FallbackRules; the trait-check service over a real temp git repo) with the model stubbed, so the run is offline and
/// deterministic. It scores the deterministic layer: what the rules settle, and what the fallbacks decide when a stubbed
/// model is unsure.
/// </summary>
internal static class GateReplay
{
    public const string TraitCheck = "trait-check";

    /// <summary>Replays the wake-gate fixture.</summary>
    public static Task<ReplayMatrix> WakeGate() => Question(WakeGateQuestion.Definition, WakeGateQuestion.Name, static d => d == WakeGateQuestion.Send);

    /// <summary>Replays the ask-check fixture.</summary>
    public static Task<ReplayMatrix> AskCheck() => Question(AskCheckQuestion.Definition, AskCheckQuestion.Name, static d => d == AskCheckQuestion.Ask);

    /// <summary>Replays the brief-scope fixture.</summary>
    public static Task<ReplayMatrix> BriefScope() => Question(BriefScopeQuestion.Definition, BriefScopeQuestion.Name, static d => d != BriefScopeQuestion.Ready);

    private static async Task<ReplayMatrix> Question<TInput>(QuestionDefinition<TInput> definition, string gate, Func<string, bool> isInterrupt)
        where TInput : class
    {
        var cases = ReplayFixture.Load(gate);

        // Warm the rules once so the timing below is the rule, not the JIT.
        foreach (var warm in cases)
        {
            _ = definition.PreRules?.Invoke(Typed<TInput>(warm));
        }

        List<ReplayRow> rows = [];
        foreach (var replayCase in cases)
        {
            var stub = replayCase.Stub ?? throw new InvalidOperationException($"{replayCase.Id} has no stubModel");
            var typed = Typed<TInput>(replayCase);
            var clock = Stopwatch.StartNew();
            _ = definition.PreRules?.Invoke(typed);
            clock.Stop();

            var provider = Cli(definition.ContentClass).Decides(stub.Decision, stub.Confidence);
            var outcome = await new QuestionRun().Ask(definition, replayCase.Input.ToJsonString(), provider);
            rows.Add(outcome is DecidedOutcome decided
                ? new ReplayRow(replayCase.Id, replayCase.Expected, decided.Decision, decided.ReasonCode == "pre-rule", clock.Elapsed.TotalMilliseconds)
                : new ReplayRow(replayCase.Id, replayCase.Expected, "escalated", ByPreRule: false, clock.Elapsed.TotalMilliseconds));
        }

        return new ReplayMatrix(rows, isInterrupt);
    }

    /// <summary>
    /// Replays the trait-check fixture: for each case a stub Jev gives the named traits the case's violation probabilities,
    /// and the service's findings are what the gate reported. The repo holds one block trait ('no-todo') and one warn trait
    /// ('no-console') over 'src/**'.
    /// </summary>
    public static async Task<ReplayMatrix> TraitChecks(CancellationToken cancellationToken)
    {
        using var repo = new TraitRepo();
        var warnTrait = TraitRepo.TraitText.Replace("no-todo", "no-console", StringComparison.Ordinal).Replace("severity: block", "severity: warn", StringComparison.Ordinal);
        if (!warnTrait.Contains("name: no-console", StringComparison.Ordinal) || !warnTrait.Contains("severity: warn", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("TraitRepo.TraitText changed shape; update the warn trait");
        }

        repo.Write(".agents/traits/no-console.yaml", warnTrait);

        List<ReplayRow> rows = [];
        foreach (var replayCase in ReplayFixture.Load(TraitCheck))
        {
            var probabilities = replayCase.Input["probabilities"]!.AsObject().ToDictionary(static p => p.Key, static p => (double)p.Value!, StringComparer.Ordinal);
            var jev = new FakeBatchClassifier(request => new BatchDecided(request.Questions.ToDictionary(
                question => question.Key,
                question => (BatchAnswer)(probabilities.TryGetValue(question.Key, out var p)
                    ? new ChoiceBatchAnswer("violation", p, new Dictionary<string, double>(StringComparer.Ordinal) { ["violation"] = p })
                    : new ChoiceBatchAnswer("ok", 1, new Dictionary<string, double>(StringComparer.Ordinal) { ["violation"] = 0 })),
                StringComparer.Ordinal)));
            using var harness = new CheckTraitsHarness(repo, jev);
            var builder = A.CheckTraitsRequest();
            var request = (string)replayCase.Input["mode"]! == "stop" ? builder.Stop().Build() : builder.Edit("src/app.ts").Build();

            var result = await harness.Service.Handle(request, cancellationToken);

            var reported = result.Value.Findings.Select(static f => f.Trait).Order(StringComparer.Ordinal).ToArray();
            rows.Add(new ReplayRow(replayCase.Id, replayCase.Expected, reported.Length == 0 ? "none" : string.Join(',', reported), ByPreRule: false, PreRuleMs: null));
        }

        return new ReplayMatrix(rows, static d => d != "none");
    }

    private static TInput Typed<TInput>(ReplayFixture replayCase)
        where TInput : class => JsonSerializer.Deserialize<TInput>(replayCase.Input.ToJsonString(), Json)!;
}
