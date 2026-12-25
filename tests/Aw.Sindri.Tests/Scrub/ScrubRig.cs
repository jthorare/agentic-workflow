using Aw.Redaction;
using Aw.Sindri.Features.OnboardRepo;
using Aw.Sindri.Features.Scrub;
using Aw.Sindri.Infrastructure.Setup;
using Aw.Sindri.Infrastructure.Text;
using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Tests.Scrub;

/// <summary>The real scrub service and hook slot over the real git adapter and the built-in redaction patterns.</summary>
internal static class ScrubRig
{
    internal static ScrubService Service() => new(new RedactingScrubber(Redactor.Default), new RedactingSecretFinder(Redactor.Default), new GitPreCommit(), Installer(), Pushed());

    internal static PreCommitRepoHooks Hooks() => new(Installer(), new GitPreCommit());

    internal static PushedScan Pushed() => new(new GitOutgoingCommits(), new GitDiffContent(), new RedactingSecretFinder(Redactor.Default), new RedactingScrubber(Redactor.Default));

    private static PreCommitInstaller Installer() => new(new GitPreCommit());
}
