using System.Globalization;
using System.Net;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Projects;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels.Projects;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Projects;

/// <summary>The Projects tab over made-up answers, with the doors to the other tabs written down.</summary>
internal sealed class ProjectsRig
{
    internal const string List = "GET /sindri/projects";
    internal const string Queue = "GET /sindri/linear/triage";
    internal const string One = "GET /sindri/projects/prj_1";
    internal const string Change = "POST /sindri/projects/prj_1/change";

    internal ProjectsRig()
    {
        var studio = new Computer(ComputerId.Create("studio").Value, "Studio", "studio.local", "dev");
        var api = new SindriApiClient(new HttpClient(Sindri), new Token(), TimeProvider.System);
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 1, 1, 9, 0, 0, TimeSpan.Zero));
        Context = new(studio, api, static () => new Uri("http://127.0.0.1:7415"), Owner, null!, clock, static _ => { })
        {
            BoardRequested = (board, card) => Went.Add($"board {board} {card ?? "-"}"),
            ReviewRequested = (repo, number) => Went.Add(string.Create(CultureInfo.InvariantCulture, $"review {repo}#{number}")),
            StartRequested = (repo, prompt) => Went.Add($"start {repo} {prompt}"),
            MateRequested = request => Went.Add($"mate {request.Prompt}"),
            Select = tab => Went.Add($"tab {tab}"),
        };
        Tab = new ProjectsViewModel(Context);
        Serve(Card("prj_1", "Export", notes: "old"), Card("prj_2", "Dark mode", origin: "attached"));
        Sindri.On(Queue, QueueOf(connected: true));
    }

    internal CannedSindri Sindri { get; } = new();

    internal FakeAppLock Owner { get; } = new() { Name = "Touch ID" };

    internal List<string> Went { get; } = [];

    internal PhoneTabContext Context { get; }

    internal ProjectsViewModel Tab { get; }

    internal PhoneProjectSheetViewModel Sheet => Assert.IsType<PhoneProjectSheetViewModel>(Tab.Panes.Picked);

    internal int Count(string route) => Sindri.Calls.Count(c => string.Equals(c, route, StringComparison.Ordinal));

    internal void Serve(params string[] cards) => Sindri.On(List, ListOf(cards));

    /// <summary>Reads the list and opens one project, in the part that holds all of them.</summary>
    internal async Task<PhoneProjectSheetViewModel> Open(string id)
    {
        await Tab.Load();
        Tab.Turn(ProjectView.All);
        Tab.Panes.Pick(id);
        return Sheet;
    }

    internal void Refuse(string route, string code, HttpStatusCode status = HttpStatusCode.Conflict) =>
        Sindri.On(route, $$"""{"title":"{{code}}","status":{{Number((int)status)}},"detail":"it changed"}""", status);

    internal static string Accepted(string id) =>
        $$"""{"accepted":{"commandId":"c1","sequence":5},"project":"{{id}}","version":9,"name":"x"}""";

    internal static string ListOf(string[] cards, string finished = "", string hidden = "") =>
        $$"""{"empty":null,"viewer":"Dana","freshness":[],"projects":[{{string.Join(',', cards)}}],"finished":[{{finished}}],"hidden":[{{hidden}}]}""";

    internal static string OneOf(string card) => $$"""{"viewer":"Dana","freshness":[],"project":{{card}},"hidden":false,"updates":[]}""";

    internal static string Card(string id, string name, string origin = "handMade", string? notes = null, int version = 1, string truth = "null", string? target = null, string state = "inProgress") =>
        $$"""{"id":"{{id}}","origin":"{{origin}}","name":"{{name}}","description":null,"state":"{{state}}","stateSetByOwner":false,"health":null,"lead":null,"target":{{Text(target)}},"openIssues":null,"counting":false,"openPrs":null,"prScope":null,"lastActivity":null,"finishedAt":null,"repos":["acme/shop"],"links":[],"notes":{{Text(notes)}},"synced":true,"version":{{Number(version)}},"truth":{{truth}}}""";

    /// <summary>What Sindri knows of a project: one PR that waits on the owner, one with red checks, and its work items.</summary>
    internal static string Truth(int done, int total, bool waits) =>
        $$"""{"openPrs":[{"url":"https://github.com/acme/shop/pull/8","repo":"acme/shop","number":8,"title":"Retry","state":"waiting","decidedAt":null,"waitingOn":"dana","waitsOnYou":{{(waits ? "true" : "false")}}},{"url":"https://github.com/acme/shop/pull/9","repo":"acme/shop","number":9,"title":"Count","state":"ciRed","decidedAt":null,"waitingOn":null}],"openItems":1,"doneItems":{{Number(done)}},"totalItems":{{Number(total)}},"runningAgents":0,"health":{"level":"atRisk","reason":"At risk: 1 of 2 PRs red"},"blockedOnYou":{{(waits ? "true" : "false")}}}""";

    internal static string OnCall(bool on) =>
        $$"""{"enabled":{{(on ? "true" : "false")}},"configured":true,"assigneeId":null,"assigneeName":null,"bugLabelId":null,"workflowSlug":"bug-to-pr","destinationSummary":"shop","lastBaselineAt":null}""";

    internal static string QueueOf(bool connected, params string[] keys) =>
        $$"""{"connected":{{(connected ? "true" : "false")}},"viewer":null,"writeEnabled":true,"feed":{"state":"ok","lastSyncedAt":null,"code":null,"reread":null},"onCall":{{OnCall(on: false)}},"items":[{{string.Join(',', keys.Select(Issue))}}],"snoozedCount":0}""";

    private static string Issue(string key) =>
        $$"""{"key":"{{key}}","record":"r","url":null,"title":"Issue {{key}}","team":{"id":"t","key":"AW"},"state":{"id":"s","name":"Triage","type":"triage"},"priority":1,"assignee":null,"project":null,"cycle":null,"labels":[],"updatedAt":"2026-01-01T08:00:00Z","link":null,"pr":null}""";

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Text(string? value) => value is null ? "null" : $"\"{value}\"";

    private sealed class Token : IHumanTokenSource
    {
        public string Location => "memory";

        public ValueTask<string?> Read(CancellationToken cancellationToken) => new("t");
    }
}
