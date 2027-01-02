using System.Text.Json.Serialization.Metadata;

namespace Aw.Sindri.Contracts.Json;

/// <summary>Every area's JSON context as one resolver; used only through 'AwJson.CreateOptions'.</summary>
public static class SindriContractsJson
{
    /// <summary>The application payloads shared by the desktop and phone clients.</summary>
    public static IJsonTypeInfoResolver App { get; } = JsonTypeInfoResolver.Combine(
        BoardsJsonContext.Default,
        CodeIndexJsonContext.Default,
        CommonJsonContext.Default,
        ConnectionsJsonContext.Default,
        ContextJsonContext.Default,
        ErrorsJsonContext.Default,
        HomeJsonContext.Default,
        JobsJsonContext.Default,
        LinearJsonContext.Default,
        MemoryJsonContext.Default,
        NoticesJsonContext.Default,
        ProjectsJsonContext.Default,
        QuotaJsonContext.Default,
        ResourcesJsonContext.Default,
        ReviewsJsonContext.Default,
        SandboxJsonContext.Default,
        SessionsJsonContext.Default,
        SetupJsonContext.Default,
        SourcesJsonContext.Default,
        WorkflowsJsonContext.Default,
        WorkshopJsonContext.Default,
        WorktreesJsonContext.Default);

    /// <summary>All application and command payloads used by the HTTP host.</summary>
    public static IJsonTypeInfoResolver Resolver { get; } = JsonTypeInfoResolver.Combine(
        App,
        BoardsHttpJsonContext.Default,
        ConnectionsHttpJsonContext.Default,
        ContextHttpJsonContext.Default,
        HomeHttpJsonContext.Default,
        JobsHttpJsonContext.Default,
        LinearHttpJsonContext.Default,
        MemoryHttpJsonContext.Default,
        ProjectsHttpJsonContext.Default,
        ResourcesHttpJsonContext.Default,
        ReviewsHttpJsonContext.Default,
        SandboxHttpJsonContext.Default,
        SessionsHttpJsonContext.Default,
        SetupHttpJsonContext.Default,
        WorkflowsHttpJsonContext.Default);
}
