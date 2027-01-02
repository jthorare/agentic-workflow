namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>The body of POST /sindri/boards/{board}/proof-gate: what the gate switches on. A rule left out stays as it is.</summary>
public sealed record EnableProofGateBody(
    bool AutoMergeProven = false, bool RequireSweeps = false, bool RequireLiveAppPack = false, ProofRunnerConfig? ProofRunner = null);
